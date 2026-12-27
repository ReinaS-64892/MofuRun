using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using Object=UnityEngine.Object;

namespace UnityEditor.Animations
{
    public partial class AnimatorController
    {
        // Set and cleared by VirtualControllerContext through AccessTools.
        [NonSerialized] internal Action OnAnimatorControllerDirty=null;
        public AnimatorController()=>MofuRun.EditorContext.Active?.controllers.Add(this);
    }
}

namespace MofuRun
{
    internal abstract partial class EditorContext
    {
        internal readonly HashSet<AnimatorController> controllers=new();
        readonly Dictionary<AnimatorController,object[]> lastCommit=new();

        // A state can be shared between multiple layers. Invalidate only
        // controllers currently observing that particular state.
        internal void StateChanged(AnimatorState state)
        {
            foreach(var ac in controllers)
            {
                if(!ac || ac.OnAnimatorControllerDirty==null)continue;
                var visited=new HashSet<AnimatorStateMachine>();
                bool Owns(AnimatorStateMachine machine)=>machine && visited.Add(machine) &&
                    (machine.defaultState==state || machine.states.Any(s=>s.state==state)
                        || machine.stateMachines.Any(m=>Owns(m.stateMachine)));
                if(ac.layers.Any(layer=>Owns(layer.stateMachine)))ac.OnAnimatorControllerDirty.Invoke();
            }
        }

        // Some serialized arrays and fields can also change in-place. Compare
        // the graph before reactivation so unchanged layers can be reused.
        internal void RememberControllers()
        {
            lastCommit.Clear();
            foreach(var ac in controllers)
                if(ac && ac.OnAnimatorControllerDirty!=null)lastCommit.Add(ac,Contents(ac).ToArray());
        }
        internal void CheckControllers()
        {
            foreach(var (controller,prior) in lastCommit)
                if(!controller || !prior.SequenceEqual(Contents(controller)))controller.OnAnimatorControllerDirty?.Invoke();
            lastCommit.Clear();
        }

        static IEnumerable<object> Contents(AnimatorController controller)
        {
            var seen=new HashSet<object>(ReferenceEqualityComparer.Instance);
            var pending=new Stack<object>();
            pending.Push(controller);
            while(pending.TryPop(out var value))
            {
                if(value==null || value is string or Type || value.GetType().IsPrimitive || value.GetType().IsEnum)
                {
                    yield return value;
                    continue;
                }
                if(value is Object asset)
                {
                    yield return asset.InstanceId;
                    yield return asset.destroyed;
                    if(value is not (Motion or AnimatorController or AnimatorState or AnimatorStateMachine or
                        AnimatorTransitionBase or StateMachineBehaviour or AvatarMask)) continue;
                    yield return asset.name;
                }
                if(!value.GetType().IsValueType && !seen.Add(value))continue;
                yield return value.GetType();
                switch(value)
                {
                    case AnimationCurve curve:
                        yield return curve.preWrapMode;
                        yield return curve.postWrapMode;
                        yield return curve.length;
                        foreach(var key in curve.keys)yield return key;
                        break;
                    case IDictionary map:
                        yield return map.Count;
                        foreach(DictionaryEntry entry in map){pending.Push(entry.Key);pending.Push(entry.Value);}
                        break;
                    case IList list:
                        yield return list.Count;
                        foreach(var item in list)pending.Push(item);
                        break;
                    default:
                        foreach(var field in AssetGraph.Fields(value.GetType()))pending.Push(field.GetValue(value));
                        break;
                }
            }
        }
    }
}
