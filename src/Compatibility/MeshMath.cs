// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Numerics;

namespace Unity.Mathematics
{
    public record struct int2(int x,int y)
    {
        public static int2 operator +(int2 v,int n)=>new(v.x+n,v.y+n);
        public int2 yx=>new(y,x);
        public int this[int i]
        {
            get=>i switch {0=>x,1=>y,_=>throw new IndexOutOfRangeException()};
            set {if(i==0)x=value;else if(i==1)y=value;else throw new IndexOutOfRangeException();}
        }
    }

    public record struct int2x2(int2 c0,int2 c1);
    public record struct bool3(bool x,bool y,bool z);
    public record struct int3(int x,int y,int z)
    {
        public int2 xy=>new(x,y);
        public int2 yz=>new(y,z);
        public int2 zx=>new(z,x);
        public static int3 operator -(int3 v,int n)=>new(v.x-n,v.y-n,v.z-n);
        public int this[int i]=>i switch {0=>x,1=>y,2=>z,_=>throw new IndexOutOfRangeException()};
        public static bool3 operator ==(int3 v,int n)=>new(v.x==n,v.y==n,v.z==n);
        public static bool3 operator !=(int3 v,int n)=>new(v.x!=n,v.y!=n,v.z!=n);
    }

    public partial record struct float3
    {
        public float3(float v):this(v,v,v){}
        public static implicit operator float3(float v)=>new(v);
        public float this[int i]=>i switch {0=>x,1=>y,2=>z,_=>throw new IndexOutOfRangeException()};
        public static float3 operator *(float3 v,float n)=>new(v.x*n,v.y*n,v.z*n);
        public static float3 operator *(float n,float3 v)=>v*n;
    }
    public partial record struct float4
    {
        public static float4 zero=>default;
        public float this[int i]
        {
            get=>i switch {0=>x,1=>y,2=>z,3=>w,_=>throw new IndexOutOfRangeException()};
            set {switch(i){case 0:x=value;break;case 1:y=value;break;case 2:z=value;break;case 3:w=value;break;default:throw new IndexOutOfRangeException();}}
        }
        public float4(float3 v,float w):this(v.x,v.y,v.z,w){}
        public float3 xyz {get=>new(x,y,z);set=>(x,y,z)=(value.x,value.y,value.z);}
        public static float4 operator +(float4 a,float4 b)=>new(a.x+b.x,a.y+b.y,a.z+b.z,a.w+b.w);
        public static float4 operator *(float4 a,float b)=>new(a.x*b,a.y*b,a.z*b,a.w*b);
    }
    public record struct float3x3(float3 c0,float3 c1,float3 c2);

    public static partial class math
    {
        public static float abs(float x)=>MathF.Abs(x);
        public static int min(int a,int b)=>Math.Min(a,b);
        public static int max(int a,int b)=>Math.Max(a,b);
        public static float saturate(float a)=>Math.Clamp(a,0,1);
        public static float rcp(float a)=>1/a;
        public static int tzcnt(ulong value)=>BitOperations.TrailingZeroCount(value);
        public static int tzcnt(uint value)=>BitOperations.TrailingZeroCount(value);
        public static float3 forward()=>new(0,0,1);
        public static float3 right()=>new(1,0,0);
        public static float3 up()=>new(0,1,0);
        public static float3 cross(float3 a,float3 b)=>new(a.y*b.z-a.z*b.y,a.z*b.x-a.x*b.z,a.x*b.y-a.y*b.x);
        public static float lengthsq(float3 v)=>dot(v,v);
        public static float distancesq(float3 a,float3 b)=>lengthsq(a-b);
        public static float distancesq(float4 a,float4 b)=>lengthsq(a-b);
        public static float distance(float3 a,float3 b)=>MathF.Sqrt(distancesq(a,b));
        public static float3 normalize(float3 v)=>v/MathF.Sqrt(lengthsq(v));
        public static float3 normalizesafe(float3 v)=>lengthsq(v)>1.17549435E-38f ? normalize(v) : default;
        public static float3 lerp(float3 a,float3 b,float t)=>a+(b-a)*t;
        public static float4 lerp(float4 a,float4 b,float t)=>a+(b-a)*t;
        public static int2 select(int2 a,int2 b,bool chooseB)=>chooseB?b:a;
        public static int3 select(int3 a,int b,bool3 mask)=>new(mask.x?b:a.x,mask.y?b:a.y,mask.z?b:a.z);
        public static bool any(bool3 v)=>v.x||v.y||v.z;
    }
}

namespace Unity.Mathematics.Geometry
{
    public readonly struct Plane
    {
        public float4 NormalAndDistance {get;}
        public float3 Normal=>NormalAndDistance.xyz;
        public Plane(float3 normal,float3 point)
        {
            var n=math.normalize(normal);
            NormalAndDistance=new(n,-math.dot(n,point));
        }
    }
    public struct MinMaxAABB
    {
        public float3 Min,Max;
        public bool IsValid=>Min.x<=Max.x && Min.y<=Max.y && Min.z<=Max.z;
        public float3 Extents=>(Max-Min)*.5f;
        public void Encapsulate(float3 p)
        {
            Min=new(MathF.Min(Min.x,p.x),MathF.Min(Min.y,p.y),MathF.Min(Min.z,p.z));
            Max=new(MathF.Max(Max.x,p.x),MathF.Max(Max.y,p.y),MathF.Max(Max.z,p.z));
        }
    }
}
