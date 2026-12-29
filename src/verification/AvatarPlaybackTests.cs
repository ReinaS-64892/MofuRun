using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using nadena.dev.modular_avatar.test._PlayModeTests;
using nadena.dev.modular_avatar.test._PlayModeTests.ReactiveComponents;
using nadena.dev.modular_avatar.test.playmode.vrchat;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

// Run the upstream coroutines against the actual controller generated
// by MA and the constraints on the built GameObjects.
internal sealed class AvatarPlaybackTests
{
    static IEnumerable<TestCaseData> Cases()
    {
        Type[] fixtures=[typeof(ObjectToggleTests),typeof(ReactiveMoveTests),typeof(MergeMotionTests),
            typeof(InfraValidationTest),typeof(NaNimationTests)];
        foreach(var fixture in fixtures)
            foreach(var method in fixture.GetMethods())
            {
                if(!method.IsDefined(typeof(UnityTestAttribute)))continue;
                if(method.GetParameters().Length==0)
                    yield return new TestCaseData(fixture,method,null).SetName(fixture.Name+"."+method.Name);
                else if(method.GetParameters() is [{ParameterType:var t}] && t==typeof(bool))
                    foreach(bool value in new[] {false,true})
                        yield return new TestCaseData(fixture,method,value).SetName($"{fixture.Name}.{method.Name}({value})");
                else throw new NotSupportedException("Unsupported coroutine "+method);
            }
    }

    [TestCaseSource(nameof(Cases))]
    public void Run(Type fixture,MethodInfo method,bool? arg)
    {
        var test=(TestBase)Activator.CreateInstance(fixture);
        test.Setup();
        try
        {
            var routine=(IEnumerator)method.Invoke(test,arg.HasValue?[arg.Value]:null);
            Advance(routine);
        }
        finally {test.Teardown();}
    }

    static void Advance(IEnumerator routine)
    {
        try
        {
            while(routine.MoveNext())
            {
                if(routine.Current is IEnumerator nested)
                {
                    Advance(nested);
                    continue;
                }
                float dt=Time.captureDeltaTime>0 ? Time.captureDeltaTime : 1f/60;
                int count=routine.Current switch
                {
                    WaitForSeconds wait=>Math.Max(1,(int)MathF.Ceiling(wait.Seconds/dt)),
                    null or WaitForFixedUpdate=>1,
                    _=>throw new NotSupportedException("Unsupported yield "+routine.Current.GetType())
                };

                for(int i=0;i<count;i++)
                    foreach(var root in SceneManager.GetActiveScene().GetRootGameObjects())
                        foreach(var animator in root.GetComponentsInChildren<Animator>())
                            if(animator.isActiveAndEnabled && animator.runtimeAnimatorController)
                                animator.Update(dt);
            }
        }
        finally {(routine as IDisposable)?.Dispose();}
    }
}
