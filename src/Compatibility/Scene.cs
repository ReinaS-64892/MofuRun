using System;
using System.Linq;
using System.Collections.Generic;
using Unilacrum;
using N = System.Numerics;


namespace UnityEngine
{
    public partial class Object
    {
        public static Mesh Instantiate(Mesh mesh) => mesh.Copy();
        internal bool destroyed;
        internal long EditVersion;
        public static implicit operator bool(Object obj) => obj is not null && !obj.destroyed;
        public static bool operator ==(Object? a,Object? b) =>
            ReferenceEquals(a,b) || (a is null && b.destroyed) || (b is null && a.destroyed);
        public static bool operator !=(Object? a,Object? b) => !(a == b);
        public override bool Equals(object other) => ReferenceEquals(this,other);
        public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);
        public static void Destroy(Object obj)=>UnityEditor.EditorApplication.delayCall+=()=>DestroyImmediate(obj);
        public static void DestroyImmediate(Object obj)
        {
            if (!obj) return;
            if (obj is RenderTexture rt) MofuRun.EditorPackages.Rendering?.Release(rt);
            if (obj is UnityEditor.Editor editor) editor.Release();
            if (obj is UnityEngine.UIElements.UIDocument document) document.panelSettings = null;
            obj.destroyed = true;
            if (obj is GameObject go)
            {
                foreach (var child in go.Children.ToArray()) DestroyImmediate(child);
                foreach (var c in go.Components)
                {
                    if (c is UnityEngine.UIElements.UIDocument ui) ui.panelSettings = null;
                    c.destroyed = true;
                    UnityEditor.EditorUtility.SetDirty(c);
                }
                if(go.transform.parent is {} parent)
                {
                    parent.gameObject.Children.Remove(go);
                    UnityEditor.EditorUtility.SetDirty(parent.gameObject);
                }
                go.Node.Scene.Remove(go.Node);
            }
            else if (obj is Component component)
            {
                if (component is MeshRenderer or SkinnedMeshRenderer)
                {
                    var node = component.gameObject.Node;
                    if(node.MeshCollider || node.RetainedMeshFilterId!="")
                        throw new InvalidOperationException($"Cannot remove renderer sharing mesh data on {node.Name}");
                    foreach(string key in new[]{"Renderer.settings","Renderer.materials","SkinnedMeshRenderer.settings"})
                        if(node.Snapshots.TryGetValue(key,out var settings))node.RemoveSnapshot(settings);
                    node.MeshId="";
                    node.MaterialId="";
                    node.RendererEnabled=true;
                    node.SetDeformation([],[],[]);
                    node.Data.ComponentOrder.Remove(node.Data.MeshFilterFileId);
                    node.Data.ComponentOrder.Remove(node.Data.MeshRendererFileId);
                    node.Data.MeshFilterFileId=node.Data.MeshRendererFileId=0;
                }
                if (component.Source != null) component.gameObject.Node.Remove(component.Source);
                component.gameObject.Components.Remove(component);
                UnityEditor.ObjectChangeEvents.Publish(UnityEditor.ObjectChangeKind.ChangeGameObjectStructure,component.gameObject.InstanceId);
            }
            UnityEditor.EditorUtility.SetDirty(obj);
        }
    }
    public partial class Component : Object
    {
        public T[] GetComponentsInChildren<T>(bool includeInactive = false) =>
            gameObject.GetComponentsInChildren<T>(includeInactive);
        public T[] GetComponentsInParent<T>(bool includeInactive=false)=>gameObject.GetComponentsInParent<T>(includeInactive);
        public Component GetComponentInParent(Type type,bool includeInactive=false)
        {
            for(var t=transform;t;t=t.parent)
                if((t==transform || includeInactive || t.gameObject.activeInHierarchy) &&
                    t.gameObject.Components.FirstOrDefault(type.IsInstanceOfType) is {} result)return result;
            return null;
        }
        public T GetComponentInParent<T>(bool includeInactive=false) where T : Component
        {
            for (var t = transform; t; t = t.parent)
                if ((t==transform || includeInactive || t.gameObject.activeInHierarchy) &&
                    t.gameObject.Components.OfType<T>().FirstOrDefault() is T result) return result;
            return null;
        }
        public bool TryGetComponent<T>(out T result)
        {
            result = gameObject.Components.OfType<T>().FirstOrDefault();
            return result!=null;
        }
        internal SceneComponent Source;
        public GameObject gameObject { get; internal set; }
        public Transform transform => gameObject.transform;
    }
    public partial class GameObject : Object
    {
        internal readonly SceneNode Node;
        internal readonly List<Component> Components = new();
        internal readonly Dictionary<string, GameObject> Objects;
        internal readonly List<GameObject> Children = new();
        public Transform transform { get; }
        public GameObject() : this("New Game Object") {}
        public GameObject(string name) : this(MofuRun.EditorContext.Current.Scene.CreateGameObject(name),MofuRun.EditorContext.Current.Objects)
        {
            RootScene=SceneManagement.SceneManager.GetActiveScene();
            Objects.Add(Node.Id,this);
            MofuRun.EditorContext.Current.Register(this);
            UnityEditor.ObjectChangeEvents.Publish(UnityEditor.ObjectChangeKind.CreateGameObjectHierarchy,InstanceId);
        }
        public GameObject(string name,params Type[] components):this(name)
        {
            foreach(var type in components)if(type!=typeof(Transform))AddComponent(type);
        }
        internal GameObject(SceneNode node, Dictionary<string, GameObject> objects)
        {
            Node = node;
            Objects = objects;
            transform = new Transform { gameObject = this };
            Components.Add(transform);
        }
        public Component GetComponentInChildren(Type type,bool includeInactive=false) =>
            GetComponentsInChildren<Component>(includeInactive).FirstOrDefault(type.IsInstanceOfType);
        public Component[] GetComponentsInChildren(Type type,bool includeInactive=false) =>
            GetComponentsInChildren<Component>(includeInactive).Where(type.IsInstanceOfType).ToArray();
        public T[] GetComponentsInChildren<T>(bool includeInactive = false)
        {
            var result = new List<T>();
            var pending = new Stack<GameObject>();
            pending.Push(this);
            while (pending.TryPop(out var current))
            {
                result.AddRange(current.Components.OfType<T>());
                for (int i = current.Children.Count - 1; i >= 0; i--)
                {
                    var child = current.Children[i];
                    if (includeInactive || child.Node.Active) pending.Push(child);
                }
            }
            return result.ToArray();
        }
    }
    public partial record struct Vector3
    {
        public float x,y,z;
        public const float kEpsilon=1e-5f;
        public Vector3(float x,float y,float z=0) => (this.x,this.y,this.z) = (x,y,z);
        public static Vector3 zero => default;
        public static Vector3 one => new(1, 1, 1);
        public static implicit operator N.Vector3(Vector3 v) => new(v.x, v.y, v.z);
        public static implicit operator Vector3(N.Vector3 v) => new(v.X, v.Y, v.Z);
    }
    // Numerics uses row vectors, so composition reverses Unity's multiplication order.
    public partial record struct Matrix4x4
    {
        public N.Matrix4x4 Value;
        public Matrix4x4(N.Matrix4x4 value) => Value = value;
        public static Matrix4x4 identity => new(N.Matrix4x4.Identity);
        public static Matrix4x4 TRS(Vector3 t, Quaternion r, Vector3 s) =>
            new(N.Matrix4x4.CreateScale(s) * N.Matrix4x4.CreateFromQuaternion(r) * N.Matrix4x4.CreateTranslation(t));
        public static Matrix4x4 operator *(Matrix4x4 a, Matrix4x4 b) => new(b.Value * a.Value);
        public Vector3 lossyScale => new(
            N.Vector3.TransformNormal(N.Vector3.UnitX, Value).Length() * (Value.GetDeterminant() < 0 ? -1 : 1),
            N.Vector3.TransformNormal(N.Vector3.UnitY, Value).Length(),
            N.Vector3.TransformNormal(N.Vector3.UnitZ, Value).Length());
    }
    public partial class Transform : Component, IEnumerable<Transform>
    {

        public int childCount => gameObject.Children.Count();
        public IEnumerator<Transform> GetEnumerator() => gameObject.Children.Select(o => o.transform).GetEnumerator();
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
        public Transform Find(string path) => path=="" ? this : Node.Find(path) is { } node ? gameObject.Objects[node.Id].transform : null;
        public bool IsChildOf(Transform ancestor)
        {
            for (var t = this; t; t = t.parent) if (t == ancestor) return true;
            return false;
        }
        SceneNode Node => gameObject.Node;
        // A parent's write also marks its descendants. Compare the path
        // against the last explicit clear without scanning entire subtrees
        // on each pose update.
        static long sequence;
        long changed=System.Threading.Interlocked.Increment(ref sequence),cleared;
        public bool hasChanged
        {
            get
            {
                for(var t=this;t;t=t.parent)if(t.changed>cleared)return true;
                return false;
            }
            set
            {
                if(value)changed=System.Threading.Interlocked.Increment(ref sequence);
                else cleared=System.Threading.Interlocked.Read(ref sequence);
            }
        }
        public Vector3 localPosition { get=>Node.LocalPosition; set {Node.LocalPosition=value;hasChanged=true;} }
        public Quaternion localRotation
        {
            get=>Node.LocalRotation;
            set
            {
                N.Quaternion q=value;
                float length=q.LengthSquared();
                Node.LocalRotation=length==0 ? N.Quaternion.Identity :
                    MathF.Abs(length-1)>1e-6f ? N.Quaternion.Normalize(q) : q;
                hasChanged=true;
            }
        }
        public Vector3 localScale { get=>Node.LocalScale; set {Node.LocalScale=value;hasChanged=true;} }
        public Matrix4x4 localToWorldMatrix => (parent?.localToWorldMatrix ?? Matrix4x4.identity)
            * Matrix4x4.TRS(localPosition, localRotation, localScale);
        public Matrix4x4 worldToLocalMatrix
        {
            get
            {
                if(N.Matrix4x4.Invert(localToWorldMatrix.Value,out var result))return new(result);
                // A zero-scale axis has no inverse. Project it to the local
                // origin and invert the other axes normally for mesh bounds.
                static float Reciprocal(float v)=>v==0?0:1/v;
                var s=localScale;
                var local=N.Matrix4x4.CreateTranslation(-localPosition)*
                    N.Matrix4x4.CreateFromQuaternion(Quaternion.Inverse(localRotation))*
                    N.Matrix4x4.CreateScale(Reciprocal(s.x),Reciprocal(s.y),Reciprocal(s.z));
                return new((parent?.worldToLocalMatrix.Value??N.Matrix4x4.Identity)*local);
            }
        }
        public Vector3 position
        {
            get => localToWorldMatrix.Value.Translation;
            set => localPosition = parent ? N.Vector3.Transform(value, parent.worldToLocalMatrix.Value) : value;
        }
        public Quaternion rotation
        {
            get => parent ? parent.rotation * localRotation : localRotation;
            set => localRotation = parent ? Quaternion.Inverse(parent.rotation) * value : value;
        }
        public Transform root { get { var node=this; while(node.parent)node=node.parent; return node; } }
        public Transform parent
        {
            get => Node.ParentId is string id ? gameObject.Objects[id].transform : null;
            set => SetParent(value,true);
        }
        public void SetParent(Transform value,bool worldPositionStays=true)
        {
                if (parent == value) return;
                if(value==this)
                {
                    Debug.LogWarning("Cannot parent a transform to itself");
                    return;
                }
                if (gameObject == MofuRun.EditorContext.Current.Root) throw new InvalidOperationException("Cannot reparent avatar root");
                if (!worldPositionStays)
                {
                    SetParentLink(value);
                    return;
                }
                // Under a singular parent a world-preserving inverse does not
                // exist. A newly created child keeps its local identity.
                if (value && !parent && localPosition==Vector3.zero && localScale==Vector3.one && localRotation==Quaternion.identity &&
                    !N.Matrix4x4.Invert(value.localToWorldMatrix.Value,out _))
                {
                    SetParentLink(value);
                    return;
                }
                var local = (value?.worldToLocalMatrix ?? Matrix4x4.identity) * localToWorldMatrix;
                // Decompose can accept a slightly sheared matrix but return a
                // non-unit quaternion. Keep the world rotation in that case too.
                if (!N.Matrix4x4.Decompose(local.Value, out var scale, out var rot, out var pos) ||
                    MathF.Abs(rot.LengthSquared()-1)>1e-6f)
                {
                    // Rotating below a nonuniformly scaled ancestor can shear
                    // the local matrix. A TRS cannot store shear, but can keep
                    // the world pose and the signed lengths of all three axes.
                    rot=value ? Quaternion.Inverse(value.rotation)*rotation : rotation;
                    var basis=((value?.localToWorldMatrix??Matrix4x4.identity)
                        * Matrix4x4.TRS(Vector3.zero,rot,Vector3.one)).lossyScale;
                    var target=lossyScale;
                    static float Ratio(float target,float basis)=>basis==0 ? 0 : target/basis;
                    scale=new(Ratio(target.x,basis.x),Ratio(target.y,basis.y),Ratio(target.z,basis.z));
                    pos=local.Value.Translation;
                }
                SetParentLink(value);
                Node.LocalPosition = pos;
                localRotation = rot;
                Node.LocalScale = scale;
        }
        private void SetParentLink(Transform target)
        {
            var previous = parent;
            if(!target)gameObject.RootScene=gameObject.scene;
            Node.SetParent(target?.Node);
            hasChanged=true;
            previous?.gameObject.Children.Remove(gameObject);
            target?.gameObject.Children.Add(gameObject);
            UnityEditor.ObjectChangeEvents.Publish(UnityEditor.ObjectChangeKind.ChangeGameObjectParent,gameObject.InstanceId);
            UnityEditor.EditorUtility.SetDirty(this);
            UnityEditor.EditorUtility.SetDirty(gameObject);
            if(previous)UnityEditor.EditorUtility.SetDirty(previous.gameObject);
            if(target)UnityEditor.EditorUtility.SetDirty(target.gameObject);
            // Keep references captured in MA's Resolving phase stable until
            // the synchronous build completes. Editor change notifications
            // occur between builds, not on each individual hierarchy edit.
        }
    }
}
