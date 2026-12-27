using System;
using N = System.Numerics;

namespace UnityEngine;

public partial record struct Vector3
{
    public static Vector3 up => new(0, 1, 0);
    public static Vector3 forward => new(0, 0, 1);
    public static Vector3 right => new(1, 0, 0);
    public float magnitude => ((N.Vector3)this).Length();
    public float sqrMagnitude => ((N.Vector3)this).LengthSquared();
    public Vector3 normalized => magnitude < 1e-6f ? zero : this / magnitude;
    public static Vector3 operator -(Vector3 v) => new(-v.x,-v.y,-v.z);
    public static Vector3 operator -(Vector3 a, Vector3 b) => new(a.x-b.x,a.y-b.y,a.z-b.z);
    public static Vector3 operator +(Vector3 a, Vector3 b) => new(a.x+b.x,a.y+b.y,a.z+b.z);
    public static Vector3 operator *(Vector3 v, float s) => new(v.x*s,v.y*s,v.z*s);
    public static Vector3 operator *(float s, Vector3 v) => v*s;
    public static Vector3 operator /(Vector3 v, float s) => new(v.x/s,v.y/s,v.z/s);
    public static float Dot(Vector3 a, Vector3 b) => N.Vector3.Dot(a,b);
    public static Vector3 Cross(Vector3 a, Vector3 b) => N.Vector3.Cross(a,b);
    public static Vector3 Scale(Vector3 a, Vector3 b) => N.Vector3.Multiply(a,b);
    public static Vector3 Project(Vector3 a, Vector3 b) => b.sqrMagnitude == 0 ? zero : b*(Dot(a,b)/b.sqrMagnitude);
}
public partial record struct Quaternion(float x, float y, float z, float w)
{
    public static Quaternion identity => new(0,0,0,1);
    public static implicit operator N.Quaternion(Quaternion q) => new(q.x,q.y,q.z,q.w);
    public static implicit operator Quaternion(N.Quaternion q) => new(q.X,q.Y,q.Z,q.W);
    public static Quaternion Inverse(Quaternion q) => N.Quaternion.Inverse(q);
    public static Vector3 operator *(Quaternion q, Vector3 v) => N.Vector3.Transform(v,(N.Quaternion)q);
    public static Quaternion operator *(Quaternion a,Quaternion b) => N.Quaternion.Multiply(a,b);
    public static Quaternion Euler(float x,float y,float z) =>
        N.Quaternion.CreateFromYawPitchRoll(y * Mathf.Deg2Rad,x * Mathf.Deg2Rad,z * Mathf.Deg2Rad);
    public static Quaternion Euler(Vector3 v) => Euler(v.x,v.y,v.z);
}
public static partial class Mathf
{
    public const float Deg2Rad = MathF.PI/180, Rad2Deg = 180/MathF.PI;
    public static float Max(float x,float y) => MathF.Max(x,y);
    public static float Min(float x,float y) => MathF.Min(x,y);
    public static float Abs(float v) => MathF.Abs(v);
    public static float Clamp(float v,float min,float max) => Math.Clamp(v,min,max);
}
