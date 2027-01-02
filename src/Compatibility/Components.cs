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
        public void Encapsulate(Vector3 point) => Encapsulate(new Bounds(point,default));
        public void Encapsulate(Bounds other) =>
            SetMinMax(N.Vector3.Min(min,other.min),N.Vector3.Max(max,other.max));
        internal Bounds Transform(Matrix4x4 matrix)
        {
            static Vector3 Abs(Vector3 v)=>new(Math.Abs(v.x),Math.Abs(v.y),Math.Abs(v.z));
            var e=extents;
            var extent=Abs(matrix.MultiplyVector(new(e.x,0,0)))+Abs(matrix.MultiplyVector(new(0,e.y,0)))+
                Abs(matrix.MultiplyVector(new(0,0,e.z)));
            return new(matrix.MultiplyPoint3x4(center),extent*2);
        }
        public override string ToString()=>$"Center: {center}, Extents: {extents}";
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
        public bool TryGetComponent<T>(out T component)=>transform.TryGetComponent(out component);
        public bool TryGetComponent(Type type,out Component component)=>transform.TryGetComponent(type,out component);
        public void GetComponents<T>(System.Collections.Generic.List<T> results)
        {
            results.Clear();
            results.AddRange(GetComponents<T>());
        }
        public void GetComponents(Type type,System.Collections.Generic.List<Component> results)
        {
            results.Clear();
            results.AddRange(GetComponents(type));
        }
        public void GetComponentsInChildren<T>(bool includeInactive,System.Collections.Generic.List<T> results)
        {
            results.Clear();
            results.AddRange(GetComponentsInChildren<T>(includeInactive));
        }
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
        public static int GetObjectEnabled(UnityEngine.Object obj) => obj switch
        {
            // These SDK components have no Inspector enable checkbox.
            // AAO treats -1 as an entry point even on an inactive GameObject.
            VRC.SDK3.Avatars.Components.VRCAvatarDescriptor or VRC.Core.PipelineManager => -1,
            Behaviour b => b.enabled ? 1 : 0,
            Renderer r => r.enabled ? 1 : 0,
            Collider c => c.enabled ? 1 : 0,
            Cloth c => c.enabled ? 1 : 0,
            LODGroup group => group.enabled ? 1 : 0,
            _ => -1
        };
        public static void SetObjectEnabled(UnityEngine.Object obj,bool enabled)
        {
            switch(obj)
            {
                case Behaviour b: b.enabled=enabled; break;
                case Renderer r: r.enabled=enabled; break;
                case Collider c: c.enabled=enabled; break;
                case Cloth c: c.enabled=enabled; break;
                case LODGroup group: group.enabled=enabled; break;
                default: throw new System.ArgumentException("Object has no enabled state.",nameof(obj));
            }
            SetDirty(obj);
        }
        public static void SetDirty(UnityEngine.Object obj)
        {
            if(obj is null || MofuRun.EditorContext.Active==null)return;
            obj.EditVersion++;
            var kind=obj is GameObject or Component ?
                ObjectChangeKind.ChangeGameObjectOrComponentProperties : ObjectChangeKind.ChangeAssetObjectProperties;
            if(!obj)kind=obj is GameObject ? ObjectChangeKind.DestroyGameObjectHierarchy : ObjectChangeKind.DestroyAssetObject;
            ObjectChangeEvents.Publish(kind,obj.InstanceId);
        }
    }
}

namespace UnityEngine
{
    public sealed class TextAsset(string contents):Object
    {
        public string text {get;internal set;}=contents;
        public byte[] bytes=>System.Text.Encoding.UTF8.GetBytes(text);
    }
}

namespace UnityEditorInternal
{
    public static class ComponentUtility
    {
        public static bool MoveComponentUp(Component component)
        {
            var go=component.gameObject;
            var index=go.Components.IndexOf(component);
            if(index<2)return false;
            (go.Components[index-1],go.Components[index])=(component,go.Components[index-1]);
            UnityEditor.ObjectChangeEvents.Publish(UnityEditor.ObjectChangeKind.ChangeGameObjectStructure,go.InstanceId);
            return true;
        }
    }
}
