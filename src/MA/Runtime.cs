using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public class PreferBinarySerializationAttribute : Attribute {}
    public class MultilineAttribute : Attribute { public MultilineAttribute(int lines=3) {} }
    public class SerializeReference : Attribute {}
}
namespace nadena.dev.ndmf.runtime
{
    public static class RuntimeUtil
    {
        internal static readonly HashSet<Type> AllRootTypes = new();
        public static bool IsPlaying => false;
        public static bool IsAvatarRoot(Transform t) => t && !t.parent;
        public static Transform FindAvatarInParents(Transform t)
        {
            while (t && t.parent) t = t.parent;
            return t;
        }
        public static string AvatarRootPath(GameObject child) => child ? RelativePath(FindAvatarInParents(child.transform).gameObject,child) : null;
        public static string RelativePath(GameObject root,GameObject child) => RelativePath(root?.transform,child?.transform);
        public static string RelativePath(Transform root, Transform child)
        {
            var path = new Stack<string>();
            for (; child != root; child=child.parent)
            {
                if (!child) return null;
                path.Push(child.name);
            }
            return string.Join("/",path);
        }
    }
}

namespace nadena.dev.modular_avatar.core.armature_lock
{
    // Edit-time constraints are never activated by the build.
    internal class MaMoveIndependentlyManager
    {
        public static readonly MaMoveIndependentlyManager Instance = new();
        public void Activate(MAMoveIndependently obj) {}
        public void Deactivate(MAMoveIndependently obj) {}
    }
    internal class ArmatureLockController : IDisposable
    {
        public static ArmatureLockController ForMerge(ModularAvatarMergeArmature merge,Func<List<(Transform,Transform)>> mapping) => new();
        public Action WhenUnstable;
        public ArmatureLockMode Mode { get; set; }
        public bool Enabled { get; set; }
        public void Dispose() {}
    }
}
namespace UnityEditor
{
    public static class PrefabUtility
    {
        public static bool IsPartOfAnyPrefab(UnityEngine.Object obj)=>false;
        public static bool IsPartOfPrefabAsset(UnityEngine.Object obj)=>false;
        public static bool IsPartOfPrefabInstance(UnityEngine.Object obj)=>false;
        public static void RecordPrefabInstancePropertyModifications(UnityEngine.Object obj){}
    }
    public static class AnimationMode
    {
        public static bool InAnimationMode()=>false;
    }
}
namespace UnityEngine
{
    public static class Gizmos
    {
        public static Color color;
        public static void DrawLineStrip(ReadOnlySpan<Vector3> points,bool loop){}
    }
}
