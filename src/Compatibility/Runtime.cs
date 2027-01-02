using System;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Unity.Burst { public class BurstCompileAttribute : Attribute
    {
        public bool DisableSafetyChecks {get;set;}
        public OptimizeFor OptimizeFor {get;set;}
    }
    public enum OptimizeFor { Performance } }
namespace UnityEngine.Serialization
{
    [AttributeUsage(AttributeTargets.Field, AllowMultiple = true)]
    public class FormerlySerializedAsAttribute(string name) : Attribute { public string oldName => name; }
}
namespace UnityEngine
{
    public class DefaultExecutionOrder : Attribute { public DefaultExecutionOrder(int priority) {} }
    public class ExecuteAlways : Attribute {}
    public class HideInInspector : Attribute {}
    public class CreateAssetMenuAttribute : Attribute { public string fileName, menuName; }
    public class PropertyAttribute : Attribute {}
    public class RangeAttribute : PropertyAttribute { public RangeAttribute(float min,float max) {} }
    public sealed class MinAttribute(float min) : PropertyAttribute { public readonly float min = min; }
    public class TooltipAttribute : PropertyAttribute { public TooltipAttribute(string text) {} }
    public sealed class HeaderAttribute(string header) : PropertyAttribute { public readonly string header=header; }
    public sealed class SpaceAttribute(float height=8) : PropertyAttribute { public readonly float height=height; }
    public class InspectorNameAttribute : PropertyAttribute { public InspectorNameAttribute(string text) {} }
    public class ScriptableObject : Object
    {
        public static T CreateInstance<T>() where T : ScriptableObject => (T)System.Activator.CreateInstance(typeof(T), true);
    }
    public partial class Object
    {
        public virtual string name { get; set; } = "";
    }
    public class Behaviour : Component { public bool enabled = true; public bool isActiveAndEnabled => enabled && gameObject.activeInHierarchy; }
    public class MonoBehaviour : Behaviour {}
    public partial class Component
    {
        // MA uses component descriptions when naming reactive effect layers.
        public override string ToString() => gameObject ? $"{name} ({GetType().FullName})" : base.ToString();
        public override string name { get => gameObject.name; set => gameObject.name = value; }
        public T GetComponent<T>() => gameObject.GetComponent<T>();
        public T[] GetComponents<T>() => gameObject.GetComponents<T>();
        public Component[] GetComponents(Type type) => gameObject.GetComponents(type);
    }
    public partial class GameObject
    {
        public GameObject gameObject=>this;
        public override string ToString() => $"{name} (UnityEngine.GameObject)";
        public override string name { get => Node.Name; set => Node.Name = value; }
        internal SceneManagement.Scene RootScene;
        public SceneManagement.Scene scene => transform.root.gameObject.RootScene;
        public string tag {get=>Node.Tag;set=>Node.Tag=value;}
        public bool CompareTag(string tag)=>Node.Tag==tag;
        public bool activeSelf => Node.Active;
        public bool activeInHierarchy => activeSelf && (!transform.parent || transform.parent.gameObject.activeInHierarchy);
        public void SetActive(bool value)
        {
            if(Node.Active==value)return;
            Node.Active=value;
            UnityEditor.EditorUtility.SetDirty(this);
        }
        public T GetComponentInParent<T>(bool includeInactive=false) where T : Component =>
            transform.GetComponentInParent<T>(includeInactive);
        public T GetComponent<T>() => Components.OfType<T>().FirstOrDefault();
        public void GetComponentsInChildren<T>(System.Collections.Generic.List<T> results)=>GetComponentsInChildren(false,results);
        public T[] GetComponents<T>() => Components.OfType<T>().ToArray();
        public Component[] GetComponents(Type type) => Components.Where(type.IsInstanceOfType).ToArray();
        public T AddComponent<T>() where T : Component => (T)AddComponent(typeof(T));
        public Component AddComponent(Type type)
        {
            if (!typeof(Component).IsAssignableFrom(type) || type == typeof(Transform)) throw new ArgumentException(type.Name);
            var component = (Component)System.Activator.CreateInstance(type, true);
            component.gameObject = this;
            MofuRun.EditorPackages.Current.InitializeComponent(component);
            Components.Add(component);
            MofuRun.EditorContext.Active?.RegisterEntity(component);
            UnityEditor.ObjectChangeEvents.Publish(UnityEditor.ObjectChangeKind.ChangeGameObjectStructure,InstanceId);
            return component;
        }
        public T GetComponentInChildren<T>(bool includeInactive = false) where T : Component =>
            GetComponentsInChildren<T>(includeInactive).FirstOrDefault();
    }
    public partial class AnimationCurve { internal Unilacrum.ComponentValue Data; }
    public record struct Vector2Int(int x, int y) { public static Vector2Int one => new(1,1); public static Vector2Int zero => default; }
    public record struct Rect(float x,float y,float width,float height)
    {
        public readonly Vector2 center => new(x + width / 2, y + height / 2);
        public Vector2 position {get=>new(x,y);set=>(x,y)=(value.x,value.y);}
        public float xMax {get=>x+width;set=>width=value-x;}
        public float xMin {get=>x;set {width+=x-value;x=value;}}
        public float yMax {get=>y+height;set=>height=value-y;}
        public float yMin {get=>y;set {height+=y-value;y=value;}}
    }
    public enum TextureFormat
    {
        Alpha8=1, ARGB4444=2, RGB24=3, RGBA32=4, ARGB32=5, RGB565=7, R16=9, DXT1=10, DXT3=11, DXT5=12, RGBA4444=13,
        BGRA32=14, RHalf=15, RGHalf=16, RGBAHalf=17, RFloat=18, RGFloat=19, RGBAFloat=20, YUY2=21, RGB9e5Float=22,
        BC6H=24, BC7=25, BC4=26, BC5=27, DXT1Crunched=28, DXT5Crunched=29,
        PVRTC_RGB2=30, PVRTC_RGBA2=31, PVRTC_RGB4=32, PVRTC_RGBA4=33, ETC_RGB4=34, ATC_RGB4=35, ATC_RGBA8=36,
        EAC_R=41, EAC_R_SIGNED=42, EAC_RG=43, EAC_RG_SIGNED=44, ETC2_RGB=45, ETC2_RGBA1=46, ETC2_RGBA8=47,
        ASTC_4x4=48, ASTC_5x5=49, ASTC_6x6=50, ASTC_8x8=51,
        ASTC_10x10=52, ASTC_12x12=53,
        ASTC_RGBA_4x4=54, ASTC_RGBA_5x5=55, ASTC_RGBA_6x6=56, ASTC_RGBA_8x8=57,
        ASTC_RGBA_10x10=58, ASTC_RGBA_12x12=59, RG16=62, R8=63, ETC_RGB4Crunched=64, ETC2_RGBA8Crunched=65,
        ASTC_HDR_4x4=66, ASTC_HDR_5x5=67, ASTC_HDR_6x6=68, ASTC_HDR_8x8=69, ASTC_HDR_10x10=70, ASTC_HDR_12x12=71,
        RG32=72, RGB48=73, RGBA64=74
    }
}
namespace UnityEditor
{
    public readonly record struct GUID(Guid Value)
    {
        public static bool TryParse(string text,out GUID result)
        {
            bool ok=Guid.TryParse(text,out var guid);
            result=new(guid);
            return ok;
        }
        public static GUID Generate() => new(Guid.NewGuid());
        public override string ToString() => Value.ToString("N");
    }
    public class InitializeOnLoadMethodAttribute : Attribute { }
    public enum PlayModeStateChange { EnteredEditMode, ExitingEditMode, EnteredPlayMode, ExitingPlayMode }
    public static class EditorApplication
    {
        public static bool isPlaying=>false;
        // NDMF queues continuations from worker threads onto the context
        // captured at startup. Only the owning thread may access a scene.
        sealed class Dispatcher:System.Threading.SynchronizationContext
        {
            readonly System.Collections.Concurrent.ConcurrentQueue<(System.Threading.SendOrPostCallback Call,object State)> queue=new();
            public override void Post(System.Threading.SendOrPostCallback callback,object state)=>queue.Enqueue((callback,state));
            internal void Tick()
            {
                int budget=queue.Count;
                while(budget-->0 && queue.TryDequeue(out var request))request.Call(request.State);
            }
        }
        static readonly Dispatcher dispatcher=new();

        public static Action<PlayModeStateChange> playModeStateChanged;
        static readonly System.Diagnostics.Stopwatch clock=System.Diagnostics.Stopwatch.StartNew();
        public static double timeSinceStartup=>clock.Elapsed.TotalSeconds;
        public static bool isPlayingOrWillChangePlaymode=>false;
        public delegate void CallbackFunction();
        public static bool isFocused=>true;
        public static Action<bool> focusChanged;
        public static CallbackFunction update;
        public static Action hierarchyChanged,quitting;
        public static CallbackFunction delayCall;
        internal static void FlushDelayed()
        {
            var context=System.Threading.SynchronizationContext.Current;
            System.Threading.SynchronizationContext.SetSynchronizationContext(dispatcher);
            try
            {
                var pending=delayCall;
                delayCall=null;
                pending?.Invoke();
                dispatcher.Tick();
                update?.Invoke();
                UIElements.PropertyTracking.Refresh();
            }
            finally {System.Threading.SynchronizationContext.SetSynchronizationContext(context);}
        }
    }
    public static partial class AssetDatabase
    {
        public static string[] FindAssets(string filter) =>
            MofuRun.EditorContext.Active?.FindAssets(filter)??[];
        public static string GUIDToAssetPath(string guid) => MofuRun.EditorPackages.Current.PackagePath(guid) ??
            MofuRun.EditorContext.Active?.AssetPath(guid) ?? guid;
        public static string GetAssetPath(Object obj) => MofuRun.EditorContext.Active?.AssetPath(obj) ?? (obj is Shader shader ? shader.Guid : "");
        public static string AssetPathToGUID(string path) => MofuRun.EditorContext.Active?.AssetGuid(path)??path;
        public static T LoadAssetAtPath<T>(string path) where T : Object
        {
            if(MofuRun.EditorContext.Active?.MainAsset(path) is T cached)return cached;
            var guid=AssetPathToGUID(path);
            if(guid=="024fb8ef5b3988c46b446863c92f4522") return new VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionsMenu() as T;
            if(guid=="03a6d797deb62f0429471c4e17ea99a7") return new VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionParameters() as T;
            if(typeof(T)==typeof(Shader)) return Shader.FromGuid(guid) as T;
            return MofuRun.EditorPackages.Current.LoadAsset(typeof(T),path,guid) as T;
        }
    }
}
