using System;
using UnityEngine;
using N = System.Numerics;

namespace UnityEngine
{
    public record struct Bounds(Vector3 center, Vector3 size)
    {
        public Vector3 extents { get => size * .5f; set => size = value * 2; }
        public void SetMinMax(Vector3 min,Vector3 max) => (center,size) = ((max+min)*.5f,max-min);
        public Vector3 min => center - extents;
        public Vector3 max => center + extents;
    }
    public partial record struct Vector3
    {
        public static float Distance(Vector3 a, Vector3 b) => (a-b).magnitude;
    }
    public partial class Transform
    {
        public Transform GetChild(int index) => gameObject.Children[index].transform;
        public Vector3 lossyScale => localToWorldMatrix.lossyScale;
        public Vector3 TransformPoint(Vector3 point) => N.Vector3.Transform(point,localToWorldMatrix.Value);
        public Vector3 InverseTransformPoint(Vector3 point) => N.Vector3.Transform(point,worldToLocalMatrix.Value);
    }
    public partial class GameObject
    {
        public bool TryGetComponent<T>(out T component) where T : Component => transform.TryGetComponent(out component);
    }
    public partial class RuntimeAnimatorController : Object {}
    public partial class AnimationClip : Object {}
    public partial class Animator : Behaviour { public RuntimeAnimatorController runtimeAnimatorController; }
    public class Cloth : Component { public bool enabled = true; }
    public class Collider : Component { public bool enabled = true; }
    public class LODGroup : Component { public bool enabled = true; }
    public class CanvasRenderer : Component {}
    public class Joint : Component {}
    public class OcclusionArea : Component {}
    public class OcclusionPortal : Component {}
    public class ParticleSystem : Component {}
    public class Rigidbody : Component {}
    public class Rigidbody2D : Component {}
    public class TextMesh : Component {}
    public class Tree : Component {}
    public class WindZone : Component {}
}
namespace UnityEditor
{
    namespace Animations { public partial class AnimatorController : RuntimeAnimatorController {} }
    public static partial class EditorUtility
    {
        public static int GetObjectEnabled(UnityEngine.Object obj) => obj is Behaviour b ? (b.enabled ? 1 : 0) : -1;
        public static void SetDirty(UnityEngine.Object obj) {} // Model changes are persisted directly.
    }
}
namespace Anatawa12.AvatarOptimizer
{
    internal static class UtilsUsingUnsafe
    {
        public static T EnumAllOne<T>() where T : struct,Enum => (T)Enum.ToObject(typeof(T),-1);
    }
    internal static partial class Utils
    {
        public static void Assert(bool condition,string explanation = null)
        {
            if (!condition) throw new InvalidOperationException(explanation ?? "AAO assertion failed");
        }
        public static bool ScaledEvenly(Vector3 v) => Math.Abs(v.x-v.y)<1e-6f && Math.Abs(v.x-v.z)<1e-6f;
    }
    internal enum TracingArea { TraceAndOptimizeDecision }
    internal static class Tracing
    {
        [System.Diagnostics.Conditional("MOFURUN_TRACE")]
        public static void Trace(TracingArea area,string message) => Console.Error.WriteLine(message);
    }
    namespace ndmf { internal class AAOEnabled { public bool Enabled { get; set; } } }
}
