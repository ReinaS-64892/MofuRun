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
        public bool HasVertexAttribute(VertexAttribute attribute) => GetVertexAttributeStream(attribute) >= 0;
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
