using System;
using System.Collections.Generic;
using UnityEngine;
using Object=UnityEngine.Object;
using nadena.dev.ndmf.platform;

namespace nadena.dev.ndmf
{
    public static partial class ObjectRegistry
    {
        public static bool TryRegisterReplacedObject(ObjectReference before,Object after)
        {
            if(before==null || !after) return false;
            if(ReferenceEquals(before.Object,after))return true;
            RegisterReplacedObject(before.Object,after);
            return true;
        }
        public static int GetEntityId(this Object obj)=>obj.GetInstanceID();
    }
    public class AssetSaver
    {
        readonly HashSet<Object> assets=new();
        public void SaveAsset(Object asset)=>assets.Add(asset);
        public bool IsTemporaryAsset(Object asset)=>assets.Contains(asset) || asset && !UnityEditor.EditorUtility.IsPersistent(asset);
    }
    public partial class BuildContext
    {
        public BuildContext(){}
        public BuildContext(GameObject root,string path):this(root,path,
            PlatformRegistry.GetPrimaryPlatformForAvatar(root)??PlatformRegistry.PlatformProviders[WellKnownPlatforms.Generic]){}
        public BuildContext(GameObject root,string path,INDMFPlatformProvider platform)
        {
            AvatarRootObject=root;
            Scene=MofuRun.SceneBinding.Active;
            PlatformProvider=platform;
        }
        public BuildContext(VRC.SDK3.Avatars.Components.VRCAvatarDescriptor descriptor,string path)
            : this(descriptor.gameObject,path,PlatformRegistry.PlatformProviders[WellKnownPlatforms.VRChatAvatar30]){}
        public AssetSaver AssetSaver {get;} = new();
        public bool IsTemporaryAsset(Object obj) => obj is Mesh mesh ? IsTemporaryAsset(mesh)
            : obj is Material material ? IsTemporaryAsset(material) : AssetSaver.IsTemporaryAsset(obj);
        public IDisposable OpenSerializationScope()=>null;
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
