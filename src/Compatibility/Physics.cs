using UnityEngine;
using N=System.Numerics;
using System;

namespace Unity.Mathematics
{
#pragma warning disable CS8981
    public static class math
    {
        public static Vector3 normalizesafe(Vector3 v)=>v.normalized;
    }
    public static class quaternion
    {
        public static Quaternion EulerXYZ(Vector3 v) => N.Quaternion.CreateFromAxisAngle(N.Vector3.UnitZ,v.z)
            * N.Quaternion.CreateFromAxisAngle(N.Vector3.UnitY,v.y)
            * N.Quaternion.CreateFromAxisAngle(N.Vector3.UnitX,v.x);
    }
#pragma warning restore CS8981
}
namespace UnityEngine
{
    namespace Animations { public interface IConstraint {} }
    public enum Space { World,Self }
    public partial class Transform
    {
        public void Rotate(Vector3 axis,float degrees,Space space)
        {
            Quaternion delta=N.Quaternion.CreateFromAxisAngle(axis.normalized,degrees*Mathf.Deg2Rad);
            if(space==Space.Self) localRotation*=delta;
            else rotation=delta*rotation;
        }
    }
    [Flags] public enum HideFlags { None=0,HideInHierarchy=1,HideInInspector=2 }
    public partial class Object {public HideFlags hideFlags;}
    public partial class Component
    {
        public string tag {get=>gameObject.Node.Tag;set=>gameObject.Node.Tag=value;}
    }
    public static partial class Mathf
    {
        public static float LerpUnclamped(float a,float b,float t)=>a+(b-a)*t;
        public static float Atan2(float y,float x)=>MathF.Atan2(y,x);
        public static float Asin(float x)=>MathF.Asin(x);
    }
}
namespace VRC.Dynamics { public abstract class VRCConstraintBase:Behaviour {} }
