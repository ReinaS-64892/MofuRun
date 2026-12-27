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
        public Vector3 TransformVector(Vector3 vector)=>N.Vector3.TransformNormal(vector,localToWorldMatrix.Value);
        public Vector3 InverseTransformVector(Vector3 vector)=>N.Vector3.TransformNormal(vector,worldToLocalMatrix.Value);
        public Vector3 TransformPoint(Vector3 point) => N.Vector3.Transform(point,localToWorldMatrix.Value);
        public Vector3 InverseTransformPoint(Vector3 point) => N.Vector3.Transform(point,worldToLocalMatrix.Value);
    }
    public partial class GameObject
    {
        public Component GetComponent(Type type)=>Components.Find(c=>type.IsInstanceOfType(c));
        public bool TryGetComponent<T>(out T component) where T : Component => transform.TryGetComponent(out component);
    }
    public partial class RuntimeAnimatorController : Object {}
    public partial class AnimationClip : Motion {}
    public partial class Animator : Behaviour { public RuntimeAnimatorController runtimeAnimatorController; }
    public partial class Cloth : Component { public bool enabled = true; }
    public class Collider : Component { public bool enabled = true; }
    public class LODGroup : Component { public bool enabled = true; }
    public class CanvasRenderer : Component {}
    public class Joint : Component
    {
        [Serialization.FormerlySerializedAs("m_ConnectedBody")]
        public Rigidbody connectedBody;
    }
    public class OcclusionArea : Component {}
    public class OcclusionPortal : Component {}
    public partial class ParticleSystem : Component {}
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
        public static void SetDirty(UnityEngine.Object obj)=>nadena.dev.ndmf.preview.ComputeContextQueries.NotifyChanged(obj);
    }
}
namespace Anatawa12.AvatarOptimizer
{
    internal static class UtilsUsingUnsafe
    {
        public static T EnumAllOne<T>() where T : struct,Enum => (T)Enum.ToObject(typeof(T),-1);
    }
    internal enum TracingArea { ApplyObjectMapping, AnimatorParser,OptimizationMetrics,OptimizeTexture, Assertions, BuildObjectMapping, TraceAndOptimizeDecision }
    internal static class Tracing
    {
        public static bool IsEnabled(TracingArea area)=>false;
        public static void TraceError(TracingArea area,string message)=>Console.Error.WriteLine(message);
        [System.Diagnostics.Conditional("MOFURUN_TRACE")]
        public static void Trace(TracingArea area,string message) => Console.Error.WriteLine(message);
    }
}
