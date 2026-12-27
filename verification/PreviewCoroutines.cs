using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Threading;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnitTests;
using MoveTests=nadena.dev.modular_avatar.test.Tests.ReactiveMovePreviewTests;
using AnalyzerTests=nadena.dev.modular_avatar.test.Tests.ReactiveObjectAnalyzerAnalyzeConstantsTest;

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
            Advance(routine);
            void Advance(IEnumerator current)
            {
                while(current.MoveNext())
                {
                if(current.Current is IEnumerator nested)
                {
                    try {Advance(nested);}
                    finally {(nested as IDisposable)?.Dispose();}
                    continue;
                }
                if(current.Current is not (null or WaitUntil))
                    throw new NotSupportedException("Unsupported coroutine instruction "+current.Current.GetType());
                do
                {
                    if(clock.Elapsed.TotalSeconds>10)Assert.Fail("Timed out waiting for coroutine");
                    frames.Update();
                } while(current.Current is WaitUntil wait && wait.keepWaiting);
                }
            }
        }
        finally
        {
            try {(routine as IDisposable)?.Dispose();}
            finally {SynchronizationContext.SetSynchronizationContext(previous);}
        }
    }

    [TestCase(typeof(MoveTests),nameof(MoveTests.FixedNullDestinationRestoresAfterItsControllerBecomesActive))]
    [TestCase(typeof(MoveTests),nameof(MoveTests.RefreshSelectsIndependentLatestWinnersForEachChannel))]
    [TestCase(typeof(MoveTests),nameof(MoveTests.UnresolvedActiveMoveDisablesOnlyItsRequestedPreviewChannelUntilDeactivated))]
    [TestCase(typeof(MoveTests),nameof(MoveTests.Inspector_TracksExternalFixToWorldChangesAndUndo))]
    [TestCase(typeof(AnalyzerTests),nameof(AnalyzerTests.CachedAnalyze_InvalidatesWhenRendererSharedMeshChanges))]
    [TestCase(typeof(AnalyzerTests),nameof(AnalyzerTests.ReactiveMovePreview_RegistersInactiveReferencesAndRefreshesStateImmediately))]
    public void ReactiveObjects(Type fixture,string name)
    {
        var test=(nadena.dev.modular_avatar.test.Tests.TestBase)Activator.CreateInstance(fixture);
        test.Setup();
        try {Run((IEnumerator)fixture.GetMethod(name).Invoke(test,null));}
        finally {test.Teardown();}
    }

    [Test]
    public void ScaleAdjusterTargets()
    {
        var test=new nadena.dev.modular_avatar.test.ScaleAdjusterTests.ScaleAdjusterTests();
        test.Setup();
        try {Run(test.ScaleAdjusterPreview_TracksInactiveSkinnedMeshRenderers());}
        finally {test.Teardown();}
    }

    [TestCase(nameof(NodeControllerTest.SessionRetriesFailedNodeOnlyWhenDependencyChanges))]
    [TestCase(nameof(NodeControllerTest.PipelineParentsPrimaryMeshProxyToOriginalTransformShadow))]
    public void PreviewPipeline(string name)
    {
        var test=new NodeControllerTest();
        test.TestBaseSetup();
        try
        {
            test.SetUp();
            try {Run((IEnumerator)typeof(NodeControllerTest).GetMethod(name).Invoke(test,null));}
            finally {test.TearDown();}
        }
        finally {test.TestBaseTeardown();}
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
