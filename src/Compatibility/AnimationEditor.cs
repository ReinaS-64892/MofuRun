using System;
using System.Reflection;
using UnityEngine;

namespace HarmonyLib
{
    // The reflected types all belong to this assembly's in-memory animation model.
    internal static class AccessTools
    {
        const BindingFlags Flags=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static;
        public static FieldInfo Field(Type type,string name)=>type.GetField(name,Flags);
        public static MethodInfo Method(Type type,string name)=>type.GetMethod(name,Flags);
    }
}
namespace UnityEngine
{
    public class AudioClip:Object
    {
        public int channels { get; internal set; }
        public int frequency { get; internal set; }
        public int samples { get; internal set; }
        public float length=>frequency==0?0:samples/(float)frequency;
    }
    public partial class AudioSource:Behaviour
    {
        public AudioClip m_audioClip,m_Resource;
        public AudioClip clip
        {
            get=>m_Resource??m_audioClip;
            set
            {
                if(clip!=value)Stop();
                m_Resource=m_audioClip=value;
            }
        }
        public float m_Volume=1,m_Pitch=1;
        public bool m_PlayOnAwake=true,Loop,Mute;
    }
    public enum WrapMode { Default, Once, Loop, PingPong=4, ClampForever=8 }
    public partial class AnimationClip { public WrapMode wrapMode; }
}
namespace UnityEditor
{
    public static partial class AnimationUtility
    {
        public static void SetAnimationClipSettings(AnimationClip clip,AnimationClipSettings settings)=>clip.settings=settings.Copy();
        public static void SetEditorCurves(AnimationClip clip,EditorCurveBinding[] bindings,AnimationCurve[] curves)
        {
            for(var i=0;i<bindings.Length;i++) SetEditorCurve(clip,bindings[i],curves[i]);
        }
        public static void SetObjectReferenceCurves(AnimationClip clip,EditorCurveBinding[] bindings,ObjectReferenceKeyframe[][] curves)
        {
            for(var i=0;i<bindings.Length;i++) SetObjectReferenceCurve(clip,bindings[i],curves[i]);
        }
    }
    public static partial class AssetDatabase
    {
        public static bool IsMainAsset(UnityEngine.Object obj)=>obj && MofuRun.EditorContext.Active?.MainAsset(GetAssetPath(obj))==obj;
        public static bool IsSubAsset(UnityEngine.Object obj)=>obj && MofuRun.EditorContext.Active?.IsSubAsset(obj)==true;
        public static string[] FindAssets(string filter,string[] folders)=>MofuRun.EditorContext.Active?.FindAssets(filter,folders)??[];
    }
    public partial class Editor
    {
        static readonly Lazy<System.Collections.Generic.Dictionary<Type, Type>> inspectors = new(() =>
        {
            var result = new System.Collections.Generic.Dictionary<Type, Type>();
            foreach (var type in TypeCache.GetTypesWithAttribute<CustomEditor>())
                if (typeof(Editor).IsAssignableFrom(type) && !type.IsAbstract &&
                    Attribute.GetCustomAttribute(type, typeof(CustomEditor)) is CustomEditor custom)
                    result.TryAdd(custom.Target, type);
            return result;
        });
        public static Editor CreateEditor(UnityEngine.Object target) =>
            inspectors.Value.TryGetValue(target.GetType(), out var type) ? CreateEditor(target, type) : new() { target = target };
        private void OnEnable()
        {
            if(target is VRC.SDK3.Avatars.Components.VRCAvatarDescriptor descriptor) descriptor.InitializeLayers();
        }
    }
}
namespace UnityEngine
{
    public partial class AnimatorOverrideController
    {
        public AnimationClip this[AnimationClip clip]
        {
            get => overrides.TryGetValue(clip,out var value) ? value ?? clip : clip;
            set => overrides[clip]=value;
        }
    }
    public class AnimationEvent
    {
        public float time,floatParameter;
        public int intParameter,messageOptions;
        public string functionName="",stringParameter="";
    }
    public partial class AnimationClip
    {
        public AnimationEvent[] events=[];
        public Bounds localBounds;
        public void ClearCurves(){curves.Clear(); objectCurves.Clear();}
    }
    public partial class Object
    {
        public static void DestroyImmediate(Object obj,bool allowDestroyingAssets)=>DestroyImmediate(obj);
    }
    public partial class Transform
    {
        public void SetLocalPositionAndRotation(Vector3 position,Quaternion rotation) => (localPosition,localRotation)=(position,rotation);
        public void SetSiblingIndex(int index)
        {
            if(!parent) return;
            var siblings=parent.gameObject.Children;
            siblings.Remove(gameObject);
            siblings.Insert(Math.Clamp(index,0,siblings.Count),gameObject);
            Node.Scene.OrderSiblings(siblings.ConvertAll(obj=>obj.Node));
        }
    }
}
namespace VRC.SDK3.Avatars.Components
{
    public class VRCAnimatorPlayAudio : VRC.SDKBase.VRC_AnimatorPlayAudio {}
    public partial class VRCAvatarDescriptor
    {
        public VRCAvatarDescriptor()=>InitializeLayers();
        internal void InitializeLayers()
        {
            static CustomAnimLayer Layer(AnimLayerType type)=>new(){type=type,isEnabled=true,isDefault=true};
            static CustomAnimLayer[] Complete(CustomAnimLayer[] values,params AnimLayerType[] types)
            {
                values??=[];
                foreach(var type in types)
                    if(!Array.Exists(values,l=>l.type==type))values=[..values,Layer(type)];
                return values;
            }
            baseAnimationLayers=Complete(baseAnimationLayers,AnimLayerType.Base,AnimLayerType.Additive,
                AnimLayerType.Gesture,AnimLayerType.Action,AnimLayerType.FX);
            specialAnimationLayers=Complete(specialAnimationLayers,AnimLayerType.Sitting,AnimLayerType.TPose,AnimLayerType.IKPose);
        }
    }
}
namespace VRC.SDKBase
{
    public class VRC_AnimatorPlayAudio : StateMachineBehaviour
    {
        public string SourcePath="",ParameterName="";
        public AudioClip[] Clips=[];
        public Vector2 Volume=Vector2.one,Pitch=Vector2.one;
        public int PlaybackOrder,VolumeApplySettings=1,PitchApplySettings=1,ClipsApplySettings=1,LoopApplySettings=1;
        public bool Loop,PlayOnEnter=true,StopOnEnter=true,PlayOnExit,StopOnExit;
        public float DelayInSeconds;
    }
}
namespace UnityEngine
{
    public partial class AnimationClip
    {
        public bool m_UseHighQualityCurve=true;
    }
    public partial class AvatarMask
    {
        public struct Element {public string m_Path;public float m_Weight;}
        public Element[] m_Elements=[];
        public bool[] body=System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Repeat(true,13));
        public int transformCount {get=>m_Elements.Length;set=>Array.Resize(ref m_Elements,value);}
        public string GetTransformPath(int index)=>m_Elements[index].m_Path;
        public void SetTransformPath(int index,string path)=>m_Elements[index].m_Path=path;
        public bool GetTransformActive(int index)=>m_Elements[index].m_Weight>0;
        public void SetTransformActive(int index,bool active)=>m_Elements[index].m_Weight=active ? 1:0;
    }
}
namespace UnityEditor.Animations
{
    public partial class BlendTree {public bool m_NormalizedBlendValues;}
}
