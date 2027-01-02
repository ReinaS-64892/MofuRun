using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Collections;
using UnityEngine.Rendering;
using N = System.Numerics;

namespace UnityEngine
{
    public readonly record struct Ray(Vector3 origin, Vector3 direction);
    public partial class Transform
    {
        public Vector3 forward => rotation * Vector3.forward;
        public Vector3 right => rotation * Vector3.right;
        public Vector3 up => rotation * Vector3.up;
    }
    public partial class Renderer
    {
        public Matrix4x4 localToWorldMatrix => transform.localToWorldMatrix;
    }
    public partial record struct Vector3
    {
        public static Vector3 Max(Vector3 a, Vector3 b) => N.Vector3.Max(a, b);
        public static Vector3 Min(Vector3 a, Vector3 b) => N.Vector3.Min(a, b);
        public static Vector3 LerpUnclamped(Vector3 a, Vector3 b, float t) => a + (b - a) * t;
    }
    public static partial class Mathf
    {
        public static float Min(params float[] values) => values.Length == 0 ? 0 : values.Min();
        public static float Sqrt(float value) => MathF.Sqrt(value);
        public static bool IsPowerOfTwo(int value) => N.BitOperations.IsPow2(value);
        public static int NextPowerOfTwo(int value) => value <= 0 ? 0 : checked((int)N.BitOperations.RoundUpToPowerOf2((uint)value));
        public static int ClosestPowerOfTwo(int value)
        {
            int next = NextPowerOfTwo(value);
            return next - value <= value - next / 2 ? next : next / 2;
        }
    }
    public partial class Mesh
    {
        public void GetTriangles(List<int> dest, int index, bool applyBaseVertex = true)
        {
            dest.Clear();
            dest.AddRange(GetTriangles(index, applyBaseVertex));
        }
        public bool HasVertexAttribute(VertexAttribute attribute) => GetVertexAttributeDimension(attribute)>0;
        public void SetVertices(System.Collections.Generic.List<Vector3> values)=>vertices=values.ToArray();
        public void SetIndices(System.Collections.Generic.List<int> indices,MeshTopology topology,int index,bool calculateBounds=true,int baseVertex=0) => SetIndices(indices.ToArray(),topology,index,calculateBounds,baseVertex);
        public void SetVertices(Vector3[] values)=>vertices=values.ToArray();
        public void SetNormals(Vector3[] values)=>normals=values.ToArray();
        public void SetTangents(Vector4[] values)=>tangents=values.ToArray();
        public void SetColors(Color[] values)=>colors=values.ToArray();

        // Outline smoothing reads area-weighted normals from a temporary
        // copy. Indices in parts already have the submesh base vertex applied.
        public void RecalculateNormals(MeshUpdateFlags flags=MeshUpdateFlags.Default)
        {
            var result=new Vector3[vertexCount];
            foreach(var (topology,indices) in parts)
            {
                if(topology is not (MeshTopology.Triangles or MeshTopology.Quads))continue;
                int stride=topology==MeshTopology.Quads ? 4 : 3;
                for(int i=0;i<indices.Length;i+=stride)
                {
                    int a=indices[i],b=indices[i+1],c=indices[i+2];
                    var normal=Vector3.Cross(vertices[b]-vertices[a],vertices[c]-vertices[a]);
                    if(stride==4)
                    {
                        int d=indices[i+3];
                        normal+=Vector3.Cross(vertices[c]-vertices[a],vertices[d]-vertices[a]);
                        result[d]+=normal;
                    }
                    result[a]+=normal;
                    result[b]+=normal;
                    result[c]+=normal;
                }
            }
            for(int i=0;i<result.Length;i++)result[i].Normalize();
            normals=result;
        }
        public void SetUVs(int index, List<Vector2> data) => SetUVs(index, data.ToArray());
        public void SetUVs(int index, List<Vector3> data) => SetUVs(index, data.ToArray());
        public void SetUVs(int index, List<Vector4> data) => SetUVs(index, data.ToArray());
        public void SetUVs(int index, NativeArray<Vector2> data) => SetUVs(index, data.ToArray());
        public void UploadMeshData(bool markNoLongerReadable) { }
    }
    public static partial class Gizmos
    {
        public static Matrix4x4 matrix;
        public static void DrawWireCube(Vector3 center, Vector3 size) { }
        public static void DrawWireSphere(Vector3 center, float radius) { }
        public static void DrawCube(Vector3 center, Vector3 size) { }
        public static void DrawLine(Vector3 from, Vector3 to) { }
        public static void DrawLineList(ReadOnlySpan<Vector3> vertices) { }
    }
}

namespace Unity.Mathematics
{
    public static partial class math
    {
        public static float f16tof32(uint value) => (float)BitConverter.UInt16BitsToHalf((ushort)value);
    }
}
