using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine.TestTools.Utils;

public sealed class Vector3EqualityComparer : IEqualityComparer<Vector3>
{
    public static readonly Vector3EqualityComparer Instance=new();
    public bool Equals(Vector3 a,Vector3 b)=>(a-b).sqrMagnitude<=1e-10f;
    public int GetHashCode(Vector3 value)=>0;
}

public sealed class QuaternionEqualityComparer : IEqualityComparer<Quaternion>
{
    public static readonly QuaternionEqualityComparer Instance=new();
    public bool Equals(Quaternion a,Quaternion b)=>Mathf.Abs(Quaternion.Dot(a,b))>=1-1e-6f;
    public int GetHashCode(Quaternion value)=>0;
}
