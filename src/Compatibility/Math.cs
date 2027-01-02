using System;
using N = System.Numerics;

namespace UnityEngine;

public partial record struct Vector3
{
    public override string ToString()=>$"({x:G}, {y:G}, {z:G})";
    public static Vector3 up => new(0, 1, 0);
    public static Vector3 down=>new(0,-1,0);
    public static Vector3 forward => new(0, 0, 1);
    public static Vector3 right => new(1, 0, 0);
    public static Vector3 left => new(-1,0,0);
    public float magnitude => ((N.Vector3)this).Length();
    public float sqrMagnitude => ((N.Vector3)this).LengthSquared();
    public static float SqrMagnitude(Vector3 v)=>v.sqrMagnitude;
    public Vector3 normalized => magnitude < 1e-6f ? zero : this / magnitude;
    public void Normalize()=>this=normalized;
    public static Vector3 Normalize(Vector3 value)=>value.normalized;
    public static Vector3 Lerp(Vector3 a,Vector3 b,float t)=>a+(b-a)*Mathf.Clamp01(t);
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
    public override string ToString()=>$"({x:G}, {y:G}, {z:G}, {w:G})";
    internal Vector3 SignedEulerAngles()
    {
        var m=N.Matrix4x4.CreateFromQuaternion(N.Quaternion.Normalize(this));
        var pitch=MathF.Asin(Math.Clamp(-m.M32,-1,1));
        bool singular=MathF.Abs(m.M32)>0.999999f;
        var yaw=singular?MathF.Atan2(-m.M13,m.M11):MathF.Atan2(m.M31,m.M33);
        var roll=singular?0:MathF.Atan2(m.M12,m.M22);
        return new Vector3(pitch,yaw,roll)*Mathf.Rad2Deg;
    }
    public Vector3 eulerAngles
    {
        get
        {
            // Unity preserves small negative angles near zero.
            static float Wrap(float degrees)=>degrees < -0.0001f*Mathf.Rad2Deg ? degrees+360 : degrees;
            var angles=SignedEulerAngles();
            return new(Wrap(angles.x),Wrap(angles.y),Wrap(angles.z));
        }
        set=>this=Euler(value);
    }
    public static Quaternion identity => new(0,0,0,1);
    public static Quaternion LookRotation(Vector3 forward, Vector3 upwards)
    {
        var z=forward.normalized;
        var x=Vector3.Cross(upwards,z).normalized;
        if(x==Vector3.zero)return FromToRotation(Vector3.forward,z);
        var y=Vector3.Cross(z,x);
        return N.Quaternion.CreateFromRotationMatrix(new N.Matrix4x4(
            x.x,x.y,x.z,0,y.x,y.y,y.z,0,z.x,z.y,z.z,0,0,0,0,1));
    }
    public static float Dot(Quaternion a,Quaternion b)=>a.x*b.x+a.y*b.y+a.z*b.z+a.w*b.w;
    public static float Angle(Quaternion a,Quaternion b)
    {
        // atan2 on the relative rotation retains precision for nearly
        // identical orientations and is independent of roundoff in |q|.
        N.Quaternion delta=N.Quaternion.Conjugate(a)*(N.Quaternion)b;
        float sine=new N.Vector3(delta.X,delta.Y,delta.Z).Length();
        return 2*MathF.Atan2(sine,MathF.Abs(delta.W))*Mathf.Rad2Deg;
    }
    public static implicit operator N.Quaternion(Quaternion q) => new(q.x,q.y,q.z,q.w);
    public static implicit operator Quaternion(N.Quaternion q) => new(q.X,q.Y,q.Z,q.W);
    public static Quaternion Inverse(Quaternion q) => N.Quaternion.Inverse(q);
    public static Vector3 operator *(Quaternion q, Vector3 v) => N.Vector3.Transform(v,(N.Quaternion)q);
    public static Quaternion operator *(Quaternion a,Quaternion b) => N.Quaternion.Multiply(a,b);
    public static Quaternion AngleAxis(float degrees,Vector3 axis)=>axis.sqrMagnitude==0 ?
        identity : N.Quaternion.CreateFromAxisAngle(N.Vector3.Normalize(axis),degrees*Mathf.Deg2Rad);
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
    public static int Clamp(int v,int min,int max)=>Math.Clamp(v,min,max);
    public static float Clamp01(float v)=>Clamp(v,0,1);
    public static float Lerp(float a,float b,float t)=>a+(b-a)*Clamp01(t);
    public static float InverseLerp(float a,float b,float value)=>a==b?0:Clamp01((value-a)/(b-a));
    public static float Pow(float value,float power)=>System.MathF.Pow(value,power);
    public static float SmoothStep(float from,float to,float t)
    {
        t=Clamp01(t);
        return Lerp(from,to,t*t*(3-2*t));
    }
}


public partial record struct Matrix4x4
{
    public override string ToString()=>Value.ToString();
    public Matrix4x4(Vector4 a,Vector4 b,Vector4 c,Vector4 d)
        :this(new N.Matrix4x4(a.x,a.y,a.z,a.w,b.x,b.y,b.z,b.w,c.x,c.y,c.z,c.w,d.x,d.y,d.z,d.w)) {}
    public Vector4 GetColumn(int index)=>index switch
    {
        0=>new(m00,m10,m20,m30),
        1=>new(m01,m11,m21,m31),
        2=>new(m02,m12,m22,m32),
        3=>new(m03,m13,m23,m33),
        _=>throw new IndexOutOfRangeException()
    };
    public Quaternion rotation
    {
        get
        {
            // Normalize the forward and up directions, keeping reflection
            // on the X scale as in lossyScale. Parents can introduce shear.
            var forward=((Vector3)GetColumn(2)).normalized;
            var right=Vector3.Cross(GetColumn(1),forward).normalized;
            if(right==Vector3.zero)return Quaternion.identity;
            var up=Vector3.Cross(forward,right);
            var basis=new Matrix4x4(right,up,forward,new(0,0,0,1));
            return N.Quaternion.Normalize(N.Quaternion.CreateFromRotationMatrix(basis.Value));
        }
    }
    public static Matrix4x4 zero => default;
    public Matrix4x4 inverse => N.Matrix4x4.Invert(Value,out var value) ? new(value) : zero;
    public Matrix4x4 transpose => new(N.Matrix4x4.Transpose(Value));
    public Vector3 MultiplyPoint3x4(Vector3 v) => N.Vector3.Transform(v,Value);
    public Vector3 MultiplyVector(Vector3 v) => N.Vector3.TransformNormal(v,Value);
    public Vector3 MultiplyPoint(Vector3 v)
    {
        var h = this * new Vector4(v.x,v.y,v.z,1);
        return new Vector3(h.x,h.y,h.z)/h.w;
    }
    public static Vector4 operator *(Matrix4x4 a, Vector4 v) => N.Vector4.Transform(v,a.Value);
    public float m00 { get => Value.M11; set => Value.M11 = value; }
    public float m01 { get => Value.M21; set => Value.M21 = value; }
    public float m02 { get => Value.M31; set => Value.M31 = value; }
    public float m03 { get => Value.M41; set => Value.M41 = value; }
    public float m10 { get => Value.M12; set => Value.M12 = value; }
    public float m11 { get => Value.M22; set => Value.M22 = value; }
    public float m12 { get => Value.M32; set => Value.M32 = value; }
    public float m13 { get => Value.M42; set => Value.M42 = value; }
    public float m20 { get => Value.M13; set => Value.M13 = value; }
    public float m21 { get => Value.M23; set => Value.M23 = value; }
    public float m22 { get => Value.M33; set => Value.M33 = value; }
    public float m23 { get => Value.M43; set => Value.M43 = value; }
    public float m30 { get => Value.M14; set => Value.M14 = value; }
    public float m31 { get => Value.M24; set => Value.M24 = value; }
    public float m32 { get => Value.M34; set => Value.M34 = value; }
    public float m33 { get => Value.M44; set => Value.M44 = value; }
}

public partial record struct Vector2(float x,float y)
{
    public static Vector2 zero=>default;
    public static Vector2 one=>new(1,1);
    public override string ToString()=>$"({x:G}, {y:G})";
    public static implicit operator Vector3(Vector2 v) => new(v.x,v.y,0);
    public static implicit operator Vector4(Vector2 v) => new(v.x,v.y,0,0);
    public static implicit operator N.Vector2(Vector2 v) => new(v.x,v.y);
    public static implicit operator Vector2(N.Vector2 v) => new(v.X,v.Y);
}
public partial record struct Vector4(float x,float y,float z = 0,float w = 0)
{
    public static implicit operator N.Vector4(Vector4 v) => new(v.x,v.y,v.z,v.w);
    public static implicit operator Vector4(N.Vector4 v) => new(v.X,v.Y,v.Z,v.W);
    public static implicit operator Vector2(Vector4 v) => new(v.x,v.y);
    public static implicit operator Vector3(Vector4 v) => new(v.x,v.y,v.z);
    public static implicit operator Vector4(Vector3 v) => new(v.x,v.y,v.z,0);
    public float sqrMagnitude=>((N.Vector4)this).LengthSquared();
    public float magnitude=>((N.Vector4)this).Length();
    public static Vector4 operator -(Vector4 a,Vector4 b)=>N.Vector4.Subtract(a,b);
    public static Vector4 operator +(Vector4 a,Vector4 b) => N.Vector4.Add(a,b);
    public static Vector4 operator *(Vector4 a,float b) => N.Vector4.Multiply(a,b);
}
public partial record struct Vector3
{
    public static Vector3 positiveInfinity => new(float.PositiveInfinity,float.PositiveInfinity,float.PositiveInfinity);
    public static implicit operator Vector2(Vector3 v) => new(v.x,v.y);
}
public static partial class Mathf
{
    public static float Sign(float v) => v < 0 ? -1 : 1;
    public static float Max(params float[] values) => System.Linq.Enumerable.Max(values);
    public static float Repeat(float value,float length)=>Clamp(value-MathF.Floor(value/length)*length,0,length);
    public static float Exp(float value)=>MathF.Exp(value);
    public static float HalfToFloat(ushort v) => (float)BitConverter.UInt16BitsToHalf(v);
    public static bool Approximately(float a,float b) => Abs(a-b) < Max(1e-6f*Max(Abs(a),Abs(b)),float.Epsilon*8);
}
public partial record struct Vector2
{
    public static Vector2 operator *(Vector2 a, Vector2 b) => N.Vector2.Multiply(a,b);
    public static Vector2 operator *(Vector2 a,float b)=>N.Vector2.Multiply(a,b);
    public static Vector2 operator +(Vector2 a, Vector2 b) => N.Vector2.Add(a,b);
}
public partial record struct Vector4
{
    public static Vector4 zero => default;
}
public static partial class Mathf
{
    public static float Floor(float value)=>MathF.Floor(value);
    public static float Cos(float value)=>MathF.Cos(value);
    public static float Sin(float value)=>MathF.Sin(value);
}
public static partial class Mathf
{
    public static float Ceil(float x)=>MathF.Ceiling(x);
    public static int CeilToInt(float x)=>(int)MathF.Ceiling(x);
    public static int Min(int a,int b)=>Math.Min(a,b);
    public static int Min(int a,int b,int c)=>Math.Min(a,Math.Min(b,c));
    public static int Max(int a,int b,int c)=>Math.Max(a,Math.Max(b,c));
    public static int Max(params int[] values)=>System.Linq.Enumerable.Max(values);
}
public partial record struct Vector2
{
    public static Vector2 Min(Vector2 a,Vector2 b)=>N.Vector2.Min(a,b);
    public static Vector2 Max(Vector2 a,Vector2 b)=>N.Vector2.Max(a,b);
    public static Vector2 operator -(Vector2 a,Vector2 b)=>N.Vector2.Subtract(a,b);
    public static Vector2 operator /(Vector2 a,Vector2 b)=>N.Vector2.Divide(a,b);
}

public static partial class Mathf { public const float Epsilon=float.Epsilon; }
public partial record struct Vector2
{
    public static float Distance(Vector2 a,Vector2 b)=>N.Vector2.Distance(a,b);
}
public partial record struct Quaternion
{
    public static Quaternion FromToRotation(Vector3 from,Vector3 to)
    {
        var a=from.normalized;
        var b=to.normalized;
        if(a==Vector3.zero || b==Vector3.zero)return identity;
        var axis=Vector3.Cross(a,b);
        float dot=Vector3.Dot(a,b);
        if(dot<0 && axis.sqrMagnitude<1e-12f)
        {
            axis=Vector3.Cross(a,MathF.Abs(a.x)<.9f?Vector3.right:Vector3.up).normalized;
            return new(axis.x,axis.y,axis.z,0);
        }
        return N.Quaternion.Normalize(new(axis.x,axis.y,axis.z,1+dot));
    }
}

public partial record struct Vector2
{
    public static Vector2 right => new(1,0);
    public float this[int i]
    {
        get => i switch { 0 => x, 1 => y, _ => throw new IndexOutOfRangeException() };
        set { if (i==0) x=value; else if (i==1) y=value; else throw new IndexOutOfRangeException(); }
    }
    public static float Dot(Vector2 a, Vector2 b) => a.x*b.x + a.y*b.y;
    public static Vector2 Scale(Vector2 a, Vector2 b) => a*b;
    public static Vector2 LerpUnclamped(Vector2 a, Vector2 b,float t) => a+(b-a)*t;
    public static Vector2 operator *(float s, Vector2 v) => v*s;
    public static Vector2 operator /(Vector2 v,float s) => new(v.x/s,v.y/s);
    public float sqrMagnitude => Dot(this,this);
    public float magnitude => MathF.Sqrt(sqrMagnitude);
    public Vector2 normalized => magnitude > 1e-5f ? this/magnitude : default;
}
public partial record struct Vector3
{
    public float this[int i] => i switch { 0 => x, 1 => y, 2 => z, _ => throw new IndexOutOfRangeException() };
}
public partial record struct Matrix4x4
{
    public float this[int i]
    {
        get
        {
            var v=GetColumn(i/4);
            return (i%4) switch { 0 => v.x, 1 => v.y, 2 => v.z, 3 => v.w, _ => throw new IndexOutOfRangeException() };
        }
    }
}
public static partial class Mathf { public const float PI = MathF.PI; }
