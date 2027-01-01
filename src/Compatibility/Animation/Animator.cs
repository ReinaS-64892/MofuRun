using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEditor.Animations;
using Object=UnityEngine.Object;

namespace UnityEngine
{
    public abstract class Motion : Object {}
    public partial class AnimationClip
    {
        public float frameRate=60;
        public bool legacy;
        public bool empty=>curves.Count==0 && objectCurves.Count==0;
        // Empty clips play for a second. A discrete object key occupies
        // its final frame, whereas a float curve ends at its last key.
        public float length
        {
            get
            {
                float end=float.NegativeInfinity;
                foreach(var curve in curves.Values)
                    if(curve.length>0)end=Math.Max(end,curve[curve.length-1].time);
                foreach(var keys in objectCurves.Values)
                    if(keys.Length>0)end=Math.Max(end,keys[^1].time+1f/frameRate);
                return float.IsNegativeInfinity(end)?1f:end;
            }
        }
        public void SetCurve(string path,Type type,string property,AnimationCurve curve)
            => UnityEditor.AnimationUtility.SetEditorCurve(this,new(path,type,property),curve);
    }
    public partial class RuntimeAnimatorController
    {
        public virtual AnimationClip[] animationClips=>[];
    }
    public partial class AnimatorOverrideController : RuntimeAnimatorController
    {
        public AnimatorOverrideController() {}
        public AnimatorOverrideController(RuntimeAnimatorController controller)=>runtimeAnimatorController=controller;
        internal readonly Dictionary<AnimationClip,AnimationClip> overrides=new();
        public RuntimeAnimatorController runtimeAnimatorController;
        public void GetOverrides(List<KeyValuePair<AnimationClip,AnimationClip>> target)
        {
            target.Clear();
            target.AddRange(overrides);
        }
        public void ApplyOverrides(IList<KeyValuePair<AnimationClip,AnimationClip>> items)
        {
            foreach(var item in items) overrides[item.Key]=item.Value;
        }
        public override AnimationClip[] animationClips=>runtimeAnimatorController.animationClips
            .Select(c=>overrides.GetValueOrDefault(c) ?? c).ToArray();
    }
    public class StateMachineBehaviour : ScriptableObject {public string debugString="";}
    public partial class AvatarMask : Object {}
    public enum AnimatorControllerParameterType { Float=1,Int=3,Bool=4,Trigger=9 }
    [Serializable]
    public class AnimatorControllerParameter
    {
        public string name="";
        public int nameHash=>Animator.StringToHash(name);
        public AnimatorControllerParameterType type;
        public float defaultFloat;
        public int defaultInt;
        public bool defaultBool;
    }
}
namespace UnityEditor
{
    public static partial class AnimationUtility
    {
        public static Object GetAnimatedObject(GameObject root,EditorCurveBinding binding)
        {
            if(!root || binding.type==null)return null;
            // Several children can share a name. Resolve the whole path
            // before choosing the first object that has the requested type.
            IEnumerable<GameObject> candidates=[root];
            if(!string.IsNullOrEmpty(binding.path))
                foreach(var segment in binding.path.Split('/'))
                    candidates=candidates.SelectMany(o=>o.Children).Where(child=>child && child.name==segment).ToArray();
            return FindTarget(candidates,binding);
        }

        internal static Object ResolvePlaybackTarget(GameObject root,EditorCurveBinding binding)
        {
            // AnimationUtility splits the path on slashes. Playback can
            // also resolve literal slashes in a child's name, in sibling order.
            var candidates=MofuRun.EditorPackages.Current.ResolveAnimationPath(root,binding.path??"");
            return FindTarget(candidates,binding);
        }

        static Object FindTarget(IEnumerable<GameObject> candidates,EditorCurveBinding binding)
        {
            foreach(var target in candidates)
            {
                if(binding.type==typeof(GameObject))return target;
                if(target.GetComponent(binding.type) is {} component)return component;
            }
            return null;
        }

        public static string CalculateTransformPath(Transform target,Transform root)=>MofuRun.EditorPackages.Current.RelativePath(root,target);
        public static EditorCurveBinding[] GetCurveBindings(AnimationClip clip)=>clip.curves.Keys.ToArray();
        public static EditorCurveBinding[] GetObjectReferenceCurveBindings(AnimationClip clip)=>clip.objectCurves.Keys.ToArray();
        public static void SetEditorCurve(AnimationClip clip,EditorCurveBinding binding,AnimationCurve curve)
        {
            if(curve==null) clip.curves.Remove(binding);
            else clip.curves[binding]=curve;
        }
        public static void SetObjectReferenceCurve(AnimationClip clip,EditorCurveBinding binding,ObjectReferenceKeyframe[] curve)
        {
            binding.isPPtrCurve=true;
            if(curve==null) clip.objectCurves.Remove(binding);
            else clip.objectCurves[binding]=curve.ToArray();
        }
    }
    namespace Animations
    {
        public partial class AnimatorController
        {
            AnimatorControllerLayer[] m_AnimatorLayers=[];
            public AnimatorControllerLayer[] layers
            {
                get=>m_AnimatorLayers;
                set
                {
                    m_AnimatorLayers=value;
                    OnAnimatorControllerDirty?.Invoke();
                }
            }
            public AnimatorControllerParameter[] parameters=[];
            public Motion GetStateEffectiveMotion(AnimatorState state,int layerIndex)=>
                layers[layerIndex].syncedLayerIndex<0 ? state.motion : layers[layerIndex].MotionFor(state);
            public void AddLayer(string name)=>AddLayer(new AnimatorControllerLayer{name=name,stateMachine=new AnimatorStateMachine{name=name}});
            public void AddLayer(AnimatorControllerLayer layer)=>layers=[..layers,layer];
            public void AddParameter(AnimatorControllerParameter param)=>ArrayUtility.Add(ref parameters,param);
            public void AddParameter(string name,AnimatorControllerParameterType type)=>AddParameter(new(){name=name,type=type});
            public override AnimationClip[] animationClips
            {
                get
                {
                    var seen=new HashSet<Object>();
                    void Walk(Motion motion)
                    {
                        if(!motion || !seen.Add(motion)) return;
                        if(motion is BlendTree tree) foreach(var child in tree.children) Walk(child.motion);
                    }
                    // Synced layers share the state graph, and have their own
                    // motion table. Visit the graph once for each such table.
                    var machines=new HashSet<AnimatorStateMachine>();
                    void Collect(AnimatorStateMachine machine,AnimatorControllerLayer layer)
                    {
                        if(!machine || !machines.Add(machine))return;
                        foreach(var item in machine.states)Walk(layer.MotionFor(item.state));
                        foreach(var group in machine.stateMachines)Collect(group.stateMachine,layer);
                    }
                    foreach(var layer in layers)
                    {
                        machines.Clear();
                        int sync=layer.syncedLayerIndex;
                        Collect((uint)sync<(uint)layers.Length ? layers[sync].stateMachine : layer.stateMachine,layer);
                    }
                    return seen.OfType<AnimationClip>().ToArray();
                }
            }
        }
        [Serializable]
        public class AnimatorControllerLayer
        {
            public string name="";
            public AnimatorStateMachine stateMachine;
            public AvatarMask avatarMask;
            public AnimatorLayerBlendingMode blendingMode;
            public int syncedLayerIndex=-1;
            public bool syncedLayerAffectsTiming,iKPass;
            public float defaultWeight;
            struct StateMotionPair { public AnimatorState m_State; public Motion m_Motion; }
            struct StateBehaviourPair { public AnimatorState m_State; public ScriptableObject[] m_Behaviours; }
            StateMotionPair[] m_Motions=[];
            StateBehaviourPair[] m_Behaviours=[];
            internal Motion MotionFor(AnimatorState state)=>
                HasOverrideMotion(state)?GetOverrideMotion(state):state?.motion;
            internal bool HasOverrideMotion(AnimatorState state)=>m_Motions.Any(p=>p.m_State==state);
            public Motion GetOverrideMotion(AnimatorState state)=>m_Motions.FirstOrDefault(p=>p.m_State==state).m_Motion;
            public void SetOverrideMotion(AnimatorState state,Motion motion)
            {
                int i=Array.FindIndex(m_Motions,p=>p.m_State==state);
                var pair=new StateMotionPair{m_State=state,m_Motion=motion};
                if(i<0) ArrayUtility.Add(ref m_Motions,pair);
                else m_Motions[i]=pair;
            }
            internal bool HasOverrideBehaviours(AnimatorState state)=>m_Behaviours.Any(p=>p.m_State==state);
            public StateMachineBehaviour[] GetOverrideBehaviours(AnimatorState state)=>
                m_Behaviours.FirstOrDefault(p=>p.m_State==state).m_Behaviours?.Cast<StateMachineBehaviour>().ToArray() ?? [];
            public void SetOverrideBehaviours(AnimatorState state,StateMachineBehaviour[] values)
            {
                int i=Array.FindIndex(m_Behaviours,p=>p.m_State==state);
                var pair=new StateBehaviourPair{m_State=state,m_Behaviours=values};
                if(i<0) ArrayUtility.Add(ref m_Behaviours,pair);
                else m_Behaviours[i]=pair;
            }
        }
        public record struct ChildAnimatorState(AnimatorState state,Vector3 position);
        public record struct ChildAnimatorStateMachine(AnimatorStateMachine stateMachine,Vector3 position);
        public partial class AnimatorStateMachine : Object
        {
            // Dots delimit full state paths. Layer names remain unchanged.
            public override string name { get=>base.name; set=>base.name=value?.Replace('.', '_')??""; }
            public ChildAnimatorState[] states=[];
            public ChildAnimatorStateMachine[] stateMachines=[];
            public AnimatorState defaultState;
            public AnimatorTransition[] entryTransitions=[];
            public AnimatorStateTransition[] anyStateTransitions=[];
            public StateMachineBehaviour[] behaviours=[];
            public Vector3 anyStatePosition,entryPosition,exitPosition,parentStateMachinePosition;
            // AAO follows serialized object references when cloning controllers.
            // Both ends of each sub-machine edge must be visited and remapped.
            struct MachineEdge
            {
                public AnimatorStateMachine machine;
                public AnimatorTransition[] transitions;
            }
            MachineEdge[] m_StateMachineTransitions=[];
            public AnimatorTransition[] GetStateMachineTransitions(AnimatorStateMachine sm)=>
                m_StateMachineTransitions.FirstOrDefault(edge=>edge.machine==sm).transitions ?? [];
            public void SetStateMachineTransitions(AnimatorStateMachine sm,AnimatorTransition[] entries)
            {
                int index=Array.FindIndex(m_StateMachineTransitions,e=>e.machine==sm);
                var edge=new MachineEdge{machine=sm,transitions=entries};
                if(index<0)ArrayUtility.Add(ref m_StateMachineTransitions,edge);
                else m_StateMachineTransitions[index]=edge;
            }
            public AnimatorStateMachine AddStateMachine(string name,Vector3 position=default)
            {
                var machine=new AnimatorStateMachine{name=name};
                ArrayUtility.Add(ref stateMachines,new ChildAnimatorStateMachine(machine,position));
                return machine;
            }
            public AnimatorState AddState(string name)=>AddState(name,default);
            public AnimatorState AddState(string name,Vector3 position)
            {
                var state=new AnimatorState{name=name};
                AddState(state,position);
                return state;
            }
            public void AddState(AnimatorState state,Vector3 position)
            {
                ArrayUtility.Add(ref states,new ChildAnimatorState(state,position));
                defaultState??=state;
            }
            public AnimatorStateTransition AddAnyStateTransition(AnimatorState destination)
            {
                var t=new AnimatorStateTransition{destinationState=destination,hasExitTime=false,
                    hasFixedDuration=true,duration=.25f,exitTime=.75f};
                ArrayUtility.Add(ref anyStateTransitions,t);
                return t;
            }
            public AnimatorTransition AddEntryTransition(AnimatorState destination)
            {
                var t=new AnimatorTransition{destinationState=destination};
                ArrayUtility.Add(ref entryTransitions,t);
                return t;
            }
            public void RemoveState(AnimatorState state)
            {
                states=states.Where(c=>c.state!=state).ToArray();
                if(defaultState==state) defaultState=states.FirstOrDefault().state;
            }
        }
        public partial class AnimatorState
        {
            public override string name { get=>base.name; set=>base.name=value?.Replace('.', '_')??""; }
            public T AddStateMachineBehaviour<T>() where T:StateMachineBehaviour
            {
                var value=(T)Activator.CreateInstance(typeof(T),true);
                ArrayUtility.Add(ref behaviours,value);
                return value;
            }
            Motion m_Motion;
            public Motion motion
            {
                get=>m_Motion;
                set
                {
                    if(ReferenceEquals(value,m_Motion))return;
                    m_Motion=value;
                    MofuRun.EditorContext.Active?.StateChanged(this);
                }
            }
            public AnimatorStateTransition[] transitions=[];
            public StateMachineBehaviour[] behaviours=[];
            public bool writeDefaultValues=true,iKOnFeet,mirror,speedParameterActive,cycleOffsetParameterActive,mirrorParameterActive,timeParameterActive;
            public float speed=1,cycleOffset;
            internal bool sdkLayerPlaceholder;
            public string tag="",speedParameter="",cycleOffsetParameter="",mirrorParameter="",timeParameter="";
            public void AddTransition(AnimatorStateTransition transition)=>ArrayUtility.Add(ref transitions,transition);
            public AnimatorStateTransition AddTransition(AnimatorStateMachine destination) => AddTransition(destination,false);
            public AnimatorStateTransition AddTransition(AnimatorStateMachine destination,bool defaultExitTime) =>
                Append(new AnimatorStateTransition{destinationStateMachine=destination},defaultExitTime);
            public AnimatorStateTransition AddTransition(AnimatorState destination) => AddTransition(destination,false);
            public AnimatorStateTransition AddTransition(AnimatorState destination,bool defaultExitTime) =>
                Append(new AnimatorStateTransition{destinationState=destination},defaultExitTime);
            public AnimatorStateTransition AddExitTransition(bool defaultExitTime=false) =>
                Append(new AnimatorStateTransition{isExit=true},defaultExitTime);

            // Adding an edge to a state sets fixed units. Constructing a
            // transition directly (e.g. NDMF virtual transitions) does not.
            AnimatorStateTransition Append(AnimatorStateTransition t,bool defaultExitTime)
            {
                t.hasFixedDuration=true;
                t.hasExitTime=defaultExitTime;
                if(defaultExitTime)
                {
                    t.duration=.25f;
                    float seconds=motion is AnimationClip clip && clip.length>0 ? clip.length : 1;
                    t.exitTime=Math.Max(0,1-t.duration/seconds);
                }
                ArrayUtility.Add(ref transitions,t);
                return t;
            }
        }
        public enum AnimatorConditionMode { If=1,IfNot=2,Greater=3,Less=4,Equals=6,NotEqual=7 }
        public record struct AnimatorCondition(AnimatorConditionMode mode,string parameter,float threshold);
        public abstract partial class AnimatorTransitionBase:Object
        {
            public AnimatorCondition[] conditions=[];
            public bool isExit,mute,solo;
            public AnimatorState destinationState;
            public AnimatorStateMachine destinationStateMachine;
            public void AddCondition(AnimatorConditionMode mode,float threshold,string parameter)
                =>ArrayUtility.Add(ref conditions,new AnimatorCondition(mode,parameter,threshold));
        }
        public class AnimatorTransition:AnimatorTransitionBase {}
        public enum TransitionInterruptionSource { None,Source,Destination,SourceThenDestination,DestinationThenSource }
        public class AnimatorStateTransition:AnimatorTransitionBase
        {
            public float duration=.1f,offset,exitTime=.9f;
            public bool hasExitTime=true,hasFixedDuration,orderedInterruption=true,canTransitionToSelf=true;
            public TransitionInterruptionSource interruptionSource;
        }
        public struct ChildMotion
        {
            public Motion motion;
            public float threshold,timeScale,cycleOffset;
            public Vector2 position;
            public string directBlendParameter;
            public bool mirror;
        }
        public partial class BlendTree:Motion
        {
            public BlendTreeType blendType;
            public string blendParameter="Blend",blendParameterY="Blend";
            float m_MinThreshold,m_MaxThreshold=1;
            bool m_UseAutomaticThresholds=true;
            ChildMotion[] m_Childs=[];
            public float minThreshold
            {
                get=>m_MinThreshold;
                set { m_MinThreshold=value; UpdateThresholds(); }
            }
            public float maxThreshold
            {
                get=>m_MaxThreshold;
                set { m_MaxThreshold=value; UpdateThresholds(); }
            }
            public bool useAutomaticThresholds
            {
                get=>m_UseAutomaticThresholds;
                set { m_UseAutomaticThresholds=value; UpdateThresholds(); }
            }
            public ChildMotion[] children
            {
                get=>(ChildMotion[])m_Childs.Clone();
                set { m_Childs=value?.ToArray()??[]; UpdateThresholds(); }
            }
            internal int ChildCount=>m_Childs.Length;
            void UpdateThresholds()
            {
                if(!useAutomaticThresholds)return;
                for(int i=0;i<m_Childs.Length;i++)
                    m_Childs[i].threshold=i==0?minThreshold:Mathf.Lerp(minThreshold,maxThreshold,(float)i/(m_Childs.Length-1));
            }
            public void AddChild(Motion child,float threshold=0)
            {
                ArrayUtility.Add(ref m_Childs,new ChildMotion {motion=child,threshold=threshold,timeScale=1,directBlendParameter="Blend"});
                UpdateThresholds();
            }
        }
    }
}
