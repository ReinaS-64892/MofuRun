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
        public AnimatorController()=>MofuRun.SceneBinding.Active?.controllers.Add(this);
    }
}

namespace MofuRun
{
    internal sealed partial class SceneBinding
    {
        internal readonly HashSet<AnimatorController> controllers=new();
        readonly Dictionary<AnimatorController,object[]> lastCommit=new();

        // Headless edits do not dispatch editor callbacks. Compare the graph
        // when NDMF next reactivates the context so unchanged layers can be reused.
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
