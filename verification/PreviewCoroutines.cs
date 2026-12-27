using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Threading;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnitTests;

internal sealed class PreviewCoroutineChecks
{
    sealed class Frames : SynchronizationContext
    {
        readonly ConcurrentQueue<(SendOrPostCallback Callback,object State)> queue=new();
        public override void Post(SendOrPostCallback callback,object state)=>queue.Enqueue((callback,state));
        public void Update()
        {
            int count=queue.Count;
            while(count-->0 && queue.TryDequeue(out var work))work.Callback(work.State);
            EditorApplication.FlushDelayed();
        }
    }

    internal static void Run(IEnumerator routine)
    {
        var previous=SynchronizationContext.Current;
        var frames=new Frames();
        SynchronizationContext.SetSynchronizationContext(frames);
        try
        {
            var clock=Stopwatch.StartNew();
            while(routine.MoveNext())
            {
                if(routine.Current is not (null or WaitUntil))
                    throw new NotSupportedException("Unsupported coroutine instruction "+routine.Current.GetType());
                do
                {
                    if(clock.Elapsed.TotalSeconds>10)Assert.Fail("Timed out waiting for coroutine");
                    frames.Update();
                } while(routine.Current is WaitUntil wait && wait.keepWaiting);
            }
        }
        finally
        {
            try {(routine as IDisposable)?.Dispose();}
            finally {SynchronizationContext.SetSynchronizationContext(previous);}
        }
    }

    [Test]
    public void ScaleAdjusterTargets()
    {
        var test=new nadena.dev.modular_avatar.test.ScaleAdjusterTests.ScaleAdjusterTests();
        test.Setup();
        try {Run(test.ScaleAdjusterPreview_TracksInactiveSkinnedMeshRenderers());}
        finally {test.Teardown();}
    }

    [TestCase(nameof(ShadowBoneManagerTest.RejectsBoneReplacementAfterAncestorStageDisposes))]
    [TestCase(nameof(ShadowBoneManagerTest.ParallelStagesReplaceTheirOwnProxies))]
    [TestCase(nameof(ShadowBoneManagerTest.ParallelStagesApplyImplicitReplacementsWhenEachRequestsTheShadow))]
    [TestCase(nameof(ShadowBoneManagerTest.LaterStageCombinesParallelExplicitAndImplicitBoneReplacements))]
    public void ShadowBoneStages(string name)
    {
        var test=new ShadowBoneManagerTest();
        test.TestBaseSetup();
        try
        {
            test.SetUp();
            try {Run((IEnumerator)typeof(ShadowBoneManagerTest).GetMethod(name).Invoke(test,null));}
            finally {test.TearDown();}
        }
        finally {test.TestBaseTeardown();}
    }
}
