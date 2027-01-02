using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace Unity.Collections.LowLevel.Unsafe
{
    public class NativeDisableContainerSafetyRestrictionAttribute : Attribute {}
}
namespace UnityEngine.Rendering
{
    public enum ShadowCastingMode { Off, On, TwoSided, ShadowsOnly }
    public enum RayTracingMode { Off, Static, DynamicTransform, DynamicGeometry, DynamicGeometryManual }
    public enum LightProbeUsage { Off, BlendProbes, UseProxyVolume, CustomProvided }
    public enum ReflectionProbeUsage { Off, BlendProbes, BlendProbesAndSkybox, Simple }
}
namespace UnityEngine.Assertions
{
    public static class Assert
    {
        public static void AreEqual<T>(T expected,T actual,string message=null)=>IsTrue(
            System.Collections.Generic.EqualityComparer<T>.Default.Equals(expected,actual),message??$"Expected {expected}, got {actual}");
        public static void AreNotEqual<T>(T expected,T actual,string message=null)=>IsFalse(
            System.Collections.Generic.EqualityComparer<T>.Default.Equals(expected,actual),message);
        public static void IsNull(object value,string message=null)=>IsTrue(value==null || value is Object obj && !obj,message);
        public static void IsNotNull(object value,string message=null)=>IsTrue(value!=null && (value is not Object obj || obj),message);
        public static void IsFalse(bool value,string message=null)=>IsTrue(!value,message);
        public static void IsTrue(bool condition,string message=null)
        {
            if(!condition) throw new InvalidOperationException(message ?? "Assertion failed");
        }
    }
}
namespace UnityEngine
{
    public enum SkinQuality {Auto, Bone1=1,Bone2=2,Bone4=4}
    public partial class Renderer
    {
        public bool forceRenderingOff {get; set;}
        public ShadowCastingMode shadowCastingMode=ShadowCastingMode.On;
        public LightProbeUsage lightProbeUsage=LightProbeUsage.BlendProbes;
        public ReflectionProbeUsage reflectionProbeUsage=ReflectionProbeUsage.BlendProbes;
        public bool receiveShadows=true, allowOcclusionWhenDynamic=true;
        public GameObject lightProbeProxyVolumeOverride;
        public Transform probeAnchor;
    }
    public partial class SkinnedMeshRenderer
    {
        public bool skinnedMotionVectors=true;
        public SkinQuality quality;
    }
    public partial class GameObject
    {
        public int layer {get => Node.Layer;set => Node.Layer=value;}
    }
    public partial class Transform
    {
        public int GetSiblingIndex() => parent ? parent.gameObject.Children.IndexOf(gameObject) : 0;
    }
    public enum FindObjectsSortMode { None, InstanceID }
    public static class Resources
    {
        public static T Load<T>(string path) where T:Object => MofuRun.EditorPackages.Current?.LoadResource(typeof(T),path) as T;
        public static Object[] FindObjectsOfTypeAll(Type type) => FindObjectsOfTypeAll<Object>()
            .Where(type.IsInstanceOfType).ToArray();
        public static T[] FindObjectsOfTypeAll<T>() where T:Object =>
            MofuRun.EditorContext.Current.Objects.Values.Where(o=>o)
            .SelectMany(o=>o.Components.Cast<Object>().Append(o)).OfType<T>().ToArray();
    }
    public partial class Object
    {
        private static int nextId;
        private int id = System.Threading.Interlocked.Increment(ref nextId);
        internal void RenewId()=>id=System.Threading.Interlocked.Increment(ref nextId);
        internal int InstanceId => id;
        public int GetInstanceID()
        {
            // AAO uses EditorUtility.InstanceIDToObject for scene objects and assets alike.
            MofuRun.EditorContext.Active?.RegisterIdentity(this);
            return id;
        }
        public static T[] FindObjectsByType<T>(FindObjectsSortMode sort) where T:Object => Resources.FindObjectsOfTypeAll<T>();
    }
    public class Animation : Behaviour
    {
        public bool playAutomatically=true;
        public AnimationClip clip;
        [SerializeField] internal AnimationClip[] clips=[];
    }
    public class BoxCollider : Collider {public Vector3 center; public Vector3 size=Vector3.one;}
    public enum WeightedMode { None, In, Out, Both }
    public record struct Keyframe(float time,float value,float inTangent,float outTangent,float inWeight,float outWeight)
    {
        public Keyframe(float time,float value,float inTangent=0,float outTangent=0)
            : this(time,value,inTangent,outTangent,1f/3,1f/3) => weightedMode=WeightedMode.None;
        public int tangentMode;
        public WeightedMode weightedMode=WeightedMode.Both;
    }
}
namespace UnityEditor
{
    public sealed class FilePathAttribute(string path,FilePathAttribute.Location location):Attribute
    {
        public enum Location { ProjectFolder, PreferencesFolder }
        public string Path { get; }=path;
        public Location Base { get; }=location;
    }

    public class ScriptableSingleton<T>:ScriptableObject where T:ScriptableObject
    {
        public static T instance {get;}=CreateInstance<T>();
        // Editor settings live for the duration of this process.
        protected void Save(bool saveAsText) {}
    }
    public class InitializeOnLoadAttribute : Attribute {}
    public static partial class EditorUtility
    {
        public static Object InstanceIDToObject(int id) => MofuRun.EditorContext.Current.FindEntity(id);
        public static bool IsPersistent(Object obj) => obj && (obj.Imported || obj is Mesh {Temporary:false} or Texture {Id:not null});
    }
    public partial class SerializedProperty
    {
        public int objectReferenceInstanceIDValue => objectReferenceValue?.GetInstanceID() ?? 0;
    }
    public partial record struct EditorCurveBinding(string path,Type type,string propertyName)
    {
        public bool isDiscreteCurve, isSerializeReferenceCurve;
        public bool isPPtrCurve {get;internal set;}
        public static EditorCurveBinding DiscreteCurve(string path,Type type,string property)=>new(path,type,property){isDiscreteCurve=true};
        public static EditorCurveBinding FloatCurve(string path,Type type,string property)=>new(path,type,property);
        public static EditorCurveBinding SerializeReferenceCurve(string path,Type type,long id,string property,bool pptr,bool discrete) =>
            new(path,type,$"managedReferences[{id}].{property}")
                {isSerializeReferenceCurve=true,isPPtrCurve=pptr,isDiscreteCurve=discrete};
        public static EditorCurveBinding PPtrCurve(string path,Type type,string property)=>new(path,type,property){isPPtrCurve=true};
    }
    public struct ObjectReferenceKeyframe {public float time; public Object value;}
    namespace Animations
    {
        public partial class AnimatorState : Object {}
        public enum AnimatorLayerBlendingMode { Override, Additive }
        public enum BlendTreeType {Simple1D,SimpleDirectional2D,FreeformDirectional2D,FreeformCartesian2D,Direct}
    }
}
namespace Unity.Collections.LowLevel.Unsafe
{
    public static partial class UnsafeUtility { public static int SizeOf<T>() => System.Runtime.CompilerServices.Unsafe.SizeOf<T>(); }
}
namespace UnityEngine
{
    public partial class GUIStyle
    {
        public GUIStyle(){}
        public GUIStyle(GUIStyle other){}
        public static readonly GUIStyle none = new();
        public float fixedWidth,fixedHeight;
        public bool wordWrap;
        public float CalcHeight(GUIContent content,float width)=>throw new NotSupportedException("Inspector UI");
    }
    public class GUILayoutOption {}
    public static partial class GUILayoutUtility
    {
        public static Rect GetRect(float width,float height,params GUILayoutOption[] options)=>throw new NotSupportedException("Inspector UI");
        public static Rect GetRect(float minWidth,float maxWidth,float minHeight,float maxHeight,GUIStyle style) => throw new NotSupportedException("Inspector UI");
    }
    public partial class Component
    {
        public Component GetComponent(Type type) => GetComponents(type).FirstOrDefault();
    }
    public static partial class Mathf
    {
        public static int FloorToInt(float x) => (int)MathF.Floor(x);
        public static int Max(int x,int y) => Math.Max(x,y);
    }
    public partial record struct Vector3
    {
        public static Vector3 negativeInfinity => new(float.NegativeInfinity,float.NegativeInfinity,float.NegativeInfinity);
    }
    public partial class AnimationClip
    {
        internal readonly Dictionary<UnityEditor.EditorCurveBinding,UnityEditor.ObjectReferenceKeyframe[]> objectCurves = new();
    }
}
namespace UnityEditor
{
    public static partial class EditorGUIUtility {public static float fieldWidth => 0;}
    public static partial class EditorGUI { public static void DrawRect(Rect bounds,Color color) => throw new NotSupportedException("Inspector UI"); }
    public static class ArrayUtility
    {
        public static void Remove<T>(ref T[] items, T item)
        {
            var index=Array.IndexOf(items,item);
            if(index<0)return;
            Array.Copy(items,index+1,items,index,items.Length-index-1);
            Array.Resize(ref items,items.Length-1);
        }
        public static void Add<T>(ref T[] items, T item)
        {
            Array.Resize(ref items,items.Length+1);
            items[^1]=item;
        }
    }
    public static partial class AnimationUtility
    {
        public static ObjectReferenceKeyframe[] GetObjectReferenceCurve(AnimationClip clip,EditorCurveBinding binding) => clip.objectCurves.GetValueOrDefault(binding with {isPPtrCurve=true})?.ToArray();
    }
    public class AssetImporter : Object
    {
        public static AssetImporter GetAtPath(string path) =>
            string.IsNullOrEmpty(path) ? null : MofuRun.EditorContext.Active?.Importer(path);
        public void SaveAndReimport() => throw new NotSupportedException("Asset import");
    }
    public partial class TextureImporter : AssetImporter { public bool isReadable, streamingMipmaps; }
}
