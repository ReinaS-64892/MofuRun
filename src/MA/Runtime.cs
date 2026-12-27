using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public class PreferBinarySerializationAttribute : Attribute {}
    public class MultilineAttribute : Attribute { public MultilineAttribute(int lines=3) {} }
    public class SerializeReference : Attribute {}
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
