using System;
using System.Collections.Generic;
using UnityEngine;
using Object=UnityEngine.Object;
using nadena.dev.ndmf.platform;

namespace UnityEditor
{
    public enum BuildTarget { NoTarget=-2, StandaloneWindows64=19, StandaloneLinux64=24, Android=13, iOS=9 }
    public static class EditorPrefs
    {
        public static bool GetBool(string key,bool fallback=false)=>SessionState.GetBool(key,fallback);
        public static void SetBool(string key,bool value)=>SessionState.SetBool(key,value);
    }
    public static class EditorUserBuildSettings
    {
        [ThreadStatic] static BuildTarget? target;
        public static BuildTarget activeBuildTarget
        {
            get=>target??BuildTarget.StandaloneWindows64;
            internal set=>target=value;
        }
    }
    public static partial class AssetDatabase { public static Object LoadMainAssetAtPath(string path)=>LoadAssetAtPath<Object>(path); }
}
namespace UnityEngine
{
    public class MissingComponentException: Exception {}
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
            set=>localRotation=Quaternion.Euler(value);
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
    public static class Selection
    {
        [ThreadStatic] static Object active;
        [ThreadStatic] public static Action selectionChanged;
        public static Object activeObject {get=>active;set{if(active==value)return;active=value;selectionChanged?.Invoke();}}
        public static GameObject activeGameObject {get=>activeObject as GameObject;set=>activeObject=value;}
        public static Object[] objects=>activeObject ? [activeObject] : [];
    }
}
