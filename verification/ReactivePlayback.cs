using MofuRun;
using NUnit.Framework;
using Unilacrum;
using UnityEngine;
using nadena.dev.modular_avatar.test.SharedInterfaces;

namespace nadena.dev.modular_avatar.test.ReactiveComponentIL;

[SetUpFixture]
public sealed class ReactiveScene
{
    SceneBinding binding;
    [OneTimeSetUp]
    public void Setup()
    {
        var scene=new SceneDocument();
        scene.CreateGameObject("Stage");
        binding=new SceneBinding(scene);
        binding.Enter();
    }
    [OneTimeTearDown]
    public void Teardown()=>binding.Exit();
}

public sealed class ReactivePlaybackTests
{
    static string[] Cases()=>ReactiveComponentILTestSharedBase.TestNames(nameof(EffectLayerRuntimeTests));
    [TestCaseSource(nameof(Cases))]
    public void Run(string test)
    {
        var routine=ReactiveComponentILTestSharedBase.InvokeTest(nameof(EffectLayerRuntimeTests),test);
        try
        {
            while(routine.MoveNext())
            {
                Assert.IsNull(routine.Current);
                foreach(var root in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
                    foreach(var animator in root.GetComponentsInChildren<Animator>())animator.Update(1f/60);
            }
        }
        finally {(routine as System.IDisposable)?.Dispose();}
    }
}
