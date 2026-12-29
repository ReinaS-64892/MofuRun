using System;
using System.Collections;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using Anatawa12.AvatarOptimizer.Test.AnimatorOptimizer;
using Anatawa12.AvatarOptimizer.Test.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEditor;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Anatawa12.AvatarOptimizer.Test;

internal sealed class OptimizerPlaybackTests
{
    static IEnumerable<TestCaseData> Cases()
    {
        Type[] fixtures=[typeof(BlendTreeTimeBehaviorChecks),typeof(AvatarRootBehaviorChecks),typeof(UnityBehaviorChecks)];
        foreach(var fixture in fixtures)
            foreach(var method in fixture.GetMethods().Where(m=>m.IsDefined(typeof(UnityTestAttribute))))
                yield return new TestCaseData(fixture,method).SetName(fixture.Name+"."+method.Name);
    }
    [TestCaseSource(nameof(Cases))]
    public void Run(Type fixture,MethodInfo method)
    {
        var scene=SceneManager.GetActiveScene();
        var previous=scene.GetRootGameObjects().ToHashSet();
        var routine=(IEnumerator)method.Invoke(System.Activator.CreateInstance(fixture),null);
        var enabled=new HashSet<CheckEnabled>();
        static void Call(CheckEnabled script,string callback)=>
            typeof(CheckEnabled).GetMethod(callback,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(script,null);

        // Let the upstream counter script observe activation changes even
        // when both changes happen within a single animation update.
        void OnChange(ref ObjectChangeEventStream stream)
        {
            GameObject go;
            switch(stream.GetEventType(0))
            {
                case ObjectChangeKind.ChangeGameObjectStructure:
                    stream.GetChangeGameObjectStructureEvent(0,out var added);
                    go=EditorUtility.InstanceIDToObject(added.instanceId) as GameObject;
                    break;
                case ObjectChangeKind.ChangeGameObjectOrComponentProperties:
                    stream.GetChangeGameObjectOrComponentPropertiesEvent(0,out var edited);
                    go=EditorUtility.InstanceIDToObject(edited.instanceId) as GameObject;
                    break;
                default:return;
            }
            if(!go||go.scene!=scene)return;
            foreach(var script in go.GetComponentsInChildren<CheckEnabled>(true))
            {
                if(script.isActiveAndEnabled)
                {
                    if(enabled.Add(script))Call(script,"OnEnable");
                }
                else if(enabled.Remove(script))Call(script,"OnDisable");
            }
        }
        ObjectChangeEvents.changesPublished+=OnChange;
        try
        {
            while(routine.MoveNext())
                switch(routine.Current)
                {
                    case EnterPlayMode:
                    case ExitPlayMode:
                        break;
                    case null:
                        foreach(var script in enabled.ToArray())if(script)Call(script,"Update");
                        foreach(var root in scene.GetRootGameObjects().Except(previous))
                            foreach(var animator in root.GetComponentsInChildren<Animator>())
                                if(animator.isActiveAndEnabled && animator.runtimeAnimatorController)
                                    animator.Update(1f/60);
                        EditorApplication.FlushDelayed();
                        break;
                    default:throw new NotSupportedException("Unsupported yield "+routine.Current.GetType());
                }
        }
        finally
        {
            ObjectChangeEvents.changesPublished-=OnChange;
            (routine as IDisposable)?.Dispose();
            EditorApplication.FlushDelayed();
            foreach(var root in scene.GetRootGameObjects().Except(previous))UnityEngine.Object.DestroyImmediate(root);
        }
    }
}
