using System;
using System.Collections.Generic;
using UnityEngine;
using Object=UnityEngine.Object;
using nadena.dev.ndmf.platform;

namespace nadena.dev.ndmf
{
    public static class EntityIdentifiers
    {
        public static int GetEntityId(this Object obj)=>obj.GetInstanceID();
    }
}
namespace UnityEditor
{
    public enum BuildTarget { StandaloneWindows64 }
    public static class EditorUserBuildSettings { public static BuildTarget activeBuildTarget=>BuildTarget.StandaloneWindows64; }
    public static class Undo { public static T AddComponent<T>(GameObject go) where T:Component=>go.AddComponent<T>(); public static void RegisterCompleteObjectUndo(Object obj,string name) {}  public static void RecordObject(Object obj,string name) {} }
    public static partial class AssetDatabase { public static Object LoadMainAssetAtPath(string path)=>LoadAssetAtPath<Object>(path); }
}
namespace UnityEngine
{
    public class MissingComponentException: Exception {}
    public class AudioSource:Behaviour {}
    public static partial class Mathf {public static float Round(float v)=>MathF.Round(v);}
    public partial class Transform
    {
        public Vector3 localEulerAngles
        {
            get
            {
                var m=System.Numerics.Matrix4x4.CreateFromQuaternion(localRotation);
                var x=MathF.Asin(Math.Clamp(-m.M32,-1,1));
                var y=MathF.Abs(m.M32)<.999999f? MathF.Atan2(m.M31,m.M33): MathF.Atan2(-m.M13,m.M11);
                var z=MathF.Abs(m.M32)<.999999f? MathF.Atan2(m.M12,m.M22):0;
                return new Vector3(x,y,z)*(180/MathF.PI);
            }
        }
    }
}

namespace UnityEngine
{
    public partial record struct Vector3 {public static Vector3 back=>new(0,0,-1);}
    public partial class Transform
    {
        public void SetPositionAndRotation(Vector3 pos,Quaternion rot){position=pos;rotation=rot;}
    }
}
namespace UnityEditor
{
    public static class Selection {public static GameObject activeGameObject=>null;}
}
